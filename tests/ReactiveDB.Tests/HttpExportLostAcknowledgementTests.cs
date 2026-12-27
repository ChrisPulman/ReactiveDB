// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks recovery using the original immutable publication addresses.</summary>
public sealed partial class HttpExportLoopbackTests
{
    /// <summary>A committed marker survives a lost reply and a retry cannot replace either object.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LostManifestAcknowledgementRecoversOriginalPublicationAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        await CheckPublicationAsync(listener, timeout);
    }

    /// <summary>Exercises both clients while the loopback listener is active.</summary>
    /// <param name="listener">Bound listener.</param>
    /// <param name="timeout">Server and client deadline.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckPublicationAsync(TcpListener listener, CancellationTokenSource timeout)
    {
        const int maximumBytes = 1024;
        const int expectedRequests = 5;
        var originalBytes = "original"u8.ToArray();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var origin = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}");
        var data = new Uri($"{origin}/operation-1/data?token=secretData");
        var manifest = new Uri($"{origin}/operation-1/manifest?token=secretManifest");
        var server = CommitWithoutReplyAsync(listener, timeout.Token);
        try
        {
            await using var original = new MemoryStream(originalBytes, writable: false);
            var error = await Assert.That(async () => await HttpObject.PublishAsync(
                data,
                manifest,
                original,
                original.Length,
                timeout.Token)).Throws<InvalidDataException>();
            await Assert.That(error!.Message.Contains("outcome is unknown", StringComparison.Ordinal)).IsTrue();
            await Assert.That(error.InnerException).IsNull();
            await Assert.That(error.Message.Contains("secret", StringComparison.Ordinal)).IsFalse();
            await using var replacement = new MemoryStream("different"u8.ToArray(), writable: false);
            _ = await Assert.That(async () => await HttpObject.PublishAsync(
                data,
                manifest,
                replacement,
                replacement.Length,
                timeout.Token)).Throws<InvalidDataException>();
            var recovered = await HttpObject.OpenPublishedAsync(data, manifest, maximumBytes, timeout.Token);
            var bytes = new byte[originalBytes.Length];
            await Assert.That(await recovered.ReadAsync(0, bytes, timeout.Token)).IsEqualTo(bytes.Length);
            await Assert.That(bytes.AsSpan().SequenceEqual(originalBytes)).IsTrue();
            var requests = await server;
            await Assert.That(requests.Length).IsEqualTo(expectedRequests);
            await Assert.That(requests[0].Body.AsSpan().SequenceEqual(originalBytes)).IsTrue();
            await Assert.That(requests[2].Body.AsSpan().SequenceEqual("different"u8)).IsTrue();
            await Assert.That(requests[2].Headers.StartsWith("PUT /operation-1/data?", StringComparison.Ordinal)).IsTrue();
            await Assert.That(requests[2].Headers.Contains("If-None-Match: *", StringComparison.OrdinalIgnoreCase)).IsTrue();
            await Assert.That(requests[3].Headers.StartsWith("GET /operation-1/manifest?", StringComparison.Ordinal)).IsTrue();
            await Assert.That(requests[4].Headers.StartsWith("GET /operation-1/data?", StringComparison.Ordinal)).IsTrue();
            await Assert.That(requests[4].Headers.Contains("If-Match: \"v1\"", StringComparison.OrdinalIgnoreCase)).IsTrue();
        }
        finally
        {
            await timeout.CancelAsync();
            try
            {
                await server;
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                // Cancellation stops the server if the client-side verification fails early.
            }
        }
    }

    /// <summary>Stores both immutable objects, closes the commit socket, rejects a retry and serves recovery.</summary>
    /// <param name="listener">Bound loopback server.</param>
    /// <param name="token">Bounded operation lifetime.</param>
    /// <returns>Requests captured in protocol order.</returns>
    private static async Task<Request[]> CommitWithoutReplyAsync(TcpListener listener, CancellationToken token)
    {
        var data = await ExchangeStoredAsync(listener, "HTTP/1.1 201 Created\r\nETag: \"v1\"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), token);
        Request manifest;
        using (var connection = await listener.AcceptTcpClientAsync(token))
        {
            await using var stream = connection.GetStream();
            manifest = await ReadRequestAsync(stream, token);
        }

        var retry = await ExchangeStoredAsync(listener, "HTTP/1.1 412 Precondition Failed\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), token);
        var markerRead = await ExchangeStoredAsync(listener, StoredResponse(manifest.Body), token);
        var dataRead = await ExchangeStoredAsync(listener, StoredResponse(data.Body), token);
        return [data, manifest, retry, markerRead, dataRead];
    }

    /// <summary>Accepts one connection and returns one fixed response.</summary>
    /// <param name="listener">Bound loopback server.</param>
    /// <param name="response">Complete HTTP response bytes.</param>
    /// <param name="token">Operation deadline.</param>
    /// <returns>Captured request.</returns>
    private static async Task<Request> ExchangeStoredAsync(TcpListener listener, byte[] response, CancellationToken token)
    {
        using var connection = await listener.AcceptTcpClientAsync(token);
        await using var stream = connection.GetStream();
        var request = await ReadRequestAsync(stream, token);
        await stream.WriteAsync(response, token);
        return request;
    }

    /// <summary>Encodes a complete stored-object response.</summary>
    /// <param name="body">Immutable bytes.</param>
    /// <returns>HTTP headers followed by the original bytes.</returns>
    private static byte[] StoredResponse(byte[] body)
    {
        var headers = Encoding.ASCII.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"HTTP/1.1 200 OK\r\nETag: \"v1\"\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
        return [.. headers, .. body];
    }
}
