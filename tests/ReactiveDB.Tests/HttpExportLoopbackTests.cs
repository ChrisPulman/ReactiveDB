// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks public HTTP publication using a bounded local TCP server.</summary>
public sealed partial class HttpExportLoopbackTests
{
    /// <summary>Maximum operation duration.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Maximum accepted request-header length.</summary>
    private const int MaximumHeaderBytes = 8192;

    /// <summary>Maximum accepted request-body length.</summary>
    private const int MaximumBodyBytes = 1024;

    /// <summary>Bytes skipped in the source before publication.</summary>
    private const int SourceOffset = 3;

    /// <summary>Published data length.</summary>
    private const int DataLength = 7;

    /// <summary>Number of publication requests.</summary>
    private const int RequestCount = 2;

    /// <summary>Index of the manifest request.</summary>
    private const int ManifestIndex = 1;

    /// <summary>Manifest magic and integer field length.</summary>
    private const int FieldLength = 8;

    /// <summary>Manifest digest offset.</summary>
    private const int DigestOffset = 16;

    /// <summary>Manifest digest length.</summary>
    private const int DigestLength = 32;

    /// <summary>Manifest tag offset.</summary>
    private const int TagOffset = DigestOffset + DigestLength;

    /// <summary>Complete manifest length for the fixture tag.</summary>
    private const int ManifestLength = 52;

    /// <summary>Publishes data and its manifest through two independently closed connections.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublicPublishSendsBothLoopbackPutsAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var origin = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}");
        var data = new Uri($"{origin}/data?token=secretData");
        var manifest = new Uri($"{origin}/manifest?token=secretManifest");
        await ExchangeAsync(listener, data, manifest, timeout);
    }

    /// <summary>Completes and verifies both sides before releasing the listener.</summary>
    /// <param name="listener">Started loopback listener.</param>
    /// <param name="data">Data object address.</param>
    /// <param name="manifest">Manifest object address.</param>
    /// <param name="timeout">Operation deadline.</param>
    /// <returns>Verification completion.</returns>
    private static async Task ExchangeAsync(
        TcpListener listener,
        Uri data,
        Uri manifest,
        CancellationTokenSource timeout)
    {
        await using var source = new MemoryStream("prepayload"u8.ToArray(), writable: false);
        source.Position = SourceOffset;
        var server = RespondAsync(listener, timeout.Token);
        try
        {
            await HttpObject.PublishAsync(data, manifest, source, DataLength, timeout.Token);
            var requests = await server;
            listener.Stop();
            await Assert.That(source.CanRead).IsTrue();
            await Assert.That(source.Position).IsEqualTo((long)(SourceOffset + DataLength));
            await Assert.That(requests.Length).IsEqualTo(RequestCount);
            await VerifyRequestsAsync(requests, data);
        }
        finally
        {
            await timeout.CancelAsync();
            _ = await server;
        }
    }

    /// <summary>Checks request ordering, conditional headers and independently decoded manifest bytes.</summary>
    /// <param name="requests">Captured requests in arrival order.</param>
    /// <param name="data">Original data URI.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyRequestsAsync(Request[] requests, Uri data)
    {
        var first = requests[0];
        var second = requests[ManifestIndex];
        await Assert.That(first.Headers.StartsWith("PUT /data?token=secretData HTTP/1.1\r\n", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(second.Headers.StartsWith("PUT /manifest?token=secretManifest HTTP/1.1\r\n", StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(first.Headers.Contains("If-None-Match: *\r\n", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(second.Headers.Contains("If-None-Match: *\r\n", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(first.Headers.Contains("Content-Type: application/octet-stream\r\n", StringComparison.OrdinalIgnoreCase))
            .IsTrue();
        await Assert.That(second.Headers.Contains("Content-Type: application/octet-stream\r\n", StringComparison.OrdinalIgnoreCase))
            .IsTrue();
        await Assert.That(first.Body.AsSpan().SequenceEqual("payload"u8)).IsTrue();
        await Assert.That(second.Body.Length).IsEqualTo(ManifestLength);
        await Assert.That(second.Body.AsSpan(0, FieldLength).SequenceEqual("RDBEX01\n"u8)).IsTrue();
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(second.Body.AsSpan(FieldLength, FieldLength)))
            .IsEqualTo((long)DataLength);
        var addressBytes = Encoding.UTF8.GetBytes(data.GetLeftPart(UriPartial.Path));
        var digest = SHA256.HashData(addressBytes);
        await Assert.That(CryptographicOperations.FixedTimeEquals(second.Body.AsSpan(DigestOffset, DigestLength), digest)).IsTrue();
        await Assert.That(second.Body.AsSpan(TagOffset).SequenceEqual("\"v1\""u8)).IsTrue();
    }

    /// <summary>Accepts two requests and sends successful responses after consuming each body.</summary>
    /// <param name="listener">Started loopback listener.</param>
    /// <param name="token">Timeout and cancellation.</param>
    /// <returns>Requests in arrival order.</returns>
    private static async Task<Request[]> RespondAsync(TcpListener listener, CancellationToken token)
    {
        var requests = new Request[RequestCount];
        for (var index = 0; index < requests.Length; index++)
        {
            using var client = await listener.AcceptTcpClientAsync(token);
            await using var stream = client.GetStream();
            requests[index] = await ReadRequestAsync(stream, token);
            var response = index == 0
                ? "HTTP/1.1 201 Created\r\nContent-Length: 0\r\nETag: \"v1\"\r\nConnection: close\r\n\r\n"u8.ToArray()
                : "HTTP/1.1 204 No Content\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray();
            await stream.WriteAsync(response, token);
        }

        return requests;
    }

    /// <summary>Reads a bounded HTTP header and its declared request body.</summary>
    /// <param name="stream">Accepted network stream.</param>
    /// <param name="token">Timeout and cancellation.</param>
    /// <returns>Detached request headers and body.</returns>
    /// <exception cref="InvalidDataException">The headers are incomplete, oversized or have an invalid length.</exception>
    private static async Task<Request> ReadRequestAsync(Stream stream, CancellationToken token)
    {
        var buffer = new byte[MaximumHeaderBytes];
        var length = 0;
        while (length < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(length, 1), token);
            if (count == 0)
            {
                throw new InvalidDataException("HTTP request ended before its headers.");
            }

            length += count;
            if (length < sizeof(int) || !buffer.AsSpan(length - sizeof(int), sizeof(int)).SequenceEqual("\r\n\r\n"u8))
            {
                continue;
            }

            var headers = Encoding.ASCII.GetString(buffer, 0, length);
            var body = new byte[ContentLength(headers)];
            await stream.ReadExactlyAsync(body, token);
            return new(headers, body);
        }

        throw new InvalidDataException("HTTP request headers exceeded the test limit.");
    }

    /// <summary>Finds and validates the request's bounded content length.</summary>
    /// <param name="headers">Decoded HTTP headers.</param>
    /// <returns>Declared body byte count.</returns>
    /// <exception cref="InvalidDataException">The header is missing or invalid.</exception>
    private static int ContentLength(string headers)
    {
        if (headers.StartsWith("GET ", StringComparison.Ordinal))
        {
            return 0;
        }

        const string prefix = "Content-Length:";
        foreach (var line in headers.Split("\r\n"))
        {
            if (!line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (int.TryParse(line.AsSpan(prefix.Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var size)
                && size is >= 0 and <= MaximumBodyBytes)
            {
                return size;
            }

            break;
        }

        throw new InvalidDataException("HTTP request has no valid content length.");
    }

    /// <summary>Detached HTTP request captured by the local server.</summary>
    /// <param name="Headers">Decoded request headers.</param>
    /// <param name="Body">Complete request body.</param>
    private sealed record Request(string Headers, byte[] Body);
}
