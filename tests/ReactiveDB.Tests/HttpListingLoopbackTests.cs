// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks the public unsigned bucket listing against an isolated loopback server.</summary>
public sealed class HttpListingLoopbackTests
{
    /// <summary>Maximum operation duration.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Maximum request-header bytes accepted by the fixture server.</summary>
    private const int MaximumHeaderBytes = 8192;

    /// <summary>Maximum number of listing pages.</summary>
    private const int MaximumPages = 1;

    /// <summary>Expected object size.</summary>
    private const long ObjectLength = 7;

    /// <summary>Lists and parses a single page using the public unsigned overload.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublicBucketListingUsesLoopbackAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var address = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/bucket"));
        await ExchangeAsync(listener, address, timeout);
    }

    /// <summary>Completes the loopback exchange before releasing its resources.</summary>
    /// <param name="listener">Started local listener.</param>
    /// <param name="bucket">Unsigned bucket endpoint.</param>
    /// <param name="timeout">Operation deadline.</param>
    /// <returns>Verification completion.</returns>
    private static async Task ExchangeAsync(TcpListener listener, Uri bucket, CancellationTokenSource timeout)
    {
        var server = RespondAsync(listener, timeout.Token);
        var listing = CollectAsync(bucket, timeout.Token);
        try
        {
            var request = await server;
            var entries = await listing;
            listener.Stop();
            await Assert.That(request.StartsWith("GET /bucket?", StringComparison.Ordinal)).IsTrue();
            await Assert.That(request.Contains("list-type=2", StringComparison.Ordinal)).IsTrue();
            await Assert.That(request.Contains("encoding-type=url", StringComparison.Ordinal)).IsTrue();
            await Assert.That(request.Contains("prefix=logs%2F", StringComparison.OrdinalIgnoreCase)).IsTrue();
            await Assert.That(request.Contains("Accept-Encoding: identity\r\n", StringComparison.OrdinalIgnoreCase)).IsTrue();
            await Assert.That(request.Contains("\r\nAuthorization:", StringComparison.OrdinalIgnoreCase)).IsFalse();
            await Assert.That(entries.Length).IsEqualTo(1);
            await Assert.That(entries[0].Key).IsEqualTo("logs/part+1.txt");
            await Assert.That(entries[0].Length).IsEqualTo(ObjectLength);
            await Assert.That(entries[0].ETag).IsEqualTo("\"v1\"");
        }
        finally
        {
            await timeout.CancelAsync();
            await Task.WhenAll(server, listing);
        }
    }

    /// <summary>Enumerates a single unsigned bucket page.</summary>
    /// <param name="bucket">Trusted loopback bucket endpoint.</param>
    /// <param name="token">Timeout and cancellation.</param>
    /// <returns>Matched entries.</returns>
    private static async Task<HttpObjectEntry[]> CollectAsync(Uri bucket, CancellationToken token) =>
        await HttpObject.ListS3Async(bucket, "logs/", "logs/*.txt", MaximumPages, token).ToArrayAsync(token);

    /// <summary>Reads one bounded request and sends one complete XML listing page.</summary>
    /// <param name="listener">Started local listener.</param>
    /// <param name="token">Timeout and cancellation.</param>
    /// <returns>The received request headers.</returns>
    /// <exception cref="InvalidDataException">The client closes early or sends oversized headers.</exception>
    private static async Task<string> RespondAsync(TcpListener listener, CancellationToken token)
    {
        using var client = await listener.AcceptTcpClientAsync(token);
        await using var stream = client.GetStream();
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

            var body = """
                <ListBucketResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/">
                  <EncodingType>url</EncodingType><IsTruncated>false</IsTruncated><KeyCount>1</KeyCount>
                  <Contents><Key>logs%2Fpart%2B1.txt</Key><Size>7</Size><ETag>&quot;v1&quot;</ETag></Contents>
                </ListBucketResult>
                """u8.ToArray();
            var header = string.Create(
                CultureInfo.InvariantCulture,
                $"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nContent-Type: application/xml\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(Encoding.ASCII.GetBytes(header), token);
            await stream.WriteAsync(body, token);
            return Encoding.ASCII.GetString(buffer, 0, length);
        }

        throw new InvalidDataException("HTTP request headers exceeded the test limit.");
    }
}
