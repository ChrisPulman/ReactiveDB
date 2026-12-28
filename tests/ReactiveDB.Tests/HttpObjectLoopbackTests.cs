// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks the public HTTP object opener against an isolated loopback server.</summary>
public sealed class HttpObjectLoopbackTests
{
    /// <summary>Maximum response bytes accepted by the object.</summary>
    private const long MaximumBytes = 64;

    /// <summary>Bound for both server and client operations.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Maximum bytes accepted for the request headers.</summary>
    private const int MaximumHeaderBytes = 8192;

    /// <summary>Expected response body length.</summary>
    private const int BodyLength = 5;

    /// <summary>Requested slice length.</summary>
    private const int SliceLength = 3;

    /// <summary>Reads a buffered 200 response through the public opener and seekable stream.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublicOpenReadsBufferedLoopbackResponseAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var address = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/object"));
        await ExchangeAsync(listener, address, timeout);
    }

    /// <summary>Reads SQL text through the public HTTP grant and its real transport.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublicSqlGrantReadsLoopbackResponseAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var address = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/object?token=private"));
        await ExchangeSqlAsync(listener, address, timeout);
    }

    /// <summary>Completes the client and server work before releasing the listener.</summary>
    /// <param name="listener">Started listener.</param>
    /// <param name="address">Loopback endpoint.</param>
    /// <param name="timeout">Operation deadline.</param>
    /// <returns>Test completion.</returns>
    private static async Task ExchangeSqlAsync(TcpListener listener, Uri address, CancellationTokenSource timeout)
    {
        using var access = new HttpSqlFileAccess((method, uri) => method == HttpMethod.Get && uri == address, MaximumBytes);
        var database = new Database();
        var options = new FileQueryOptions(BodyLength) { RemoteFiles = access };
        var server = RespondAsync(listener, timeout.Token);
        try
        {
            var rows = await database.QueryFilesSqlAsync($"SELECT * FROM read_text('{address}')", options, timeout.Token).ToArrayAsync();
            await Assert.That((await server).StartsWith("GET /object?token=private HTTP/1.1\r\n", StringComparison.Ordinal)).IsTrue();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["filename"] as string).IsEqualTo("remote");
            await Assert.That(rows[0]["content"] as string).IsEqualTo("hello");
            await Assert.That(rows[0]["last_modified"]).IsNull();
        }
        finally
        {
            await timeout.CancelAsync();
            _ = await server;
        }
    }

    /// <summary>Completes both sides of the loopback exchange before releasing resources.</summary>
    /// <param name="listener">Started listener.</param>
    /// <param name="address">Loopback endpoint.</param>
    /// <param name="timeout">Operation deadline.</param>
    /// <returns>Test completion.</returns>
    private static async Task ExchangeAsync(TcpListener listener, Uri address, CancellationTokenSource timeout)
    {
        var server = RespondAsync(listener, timeout.Token);
        var opening = HttpObject.OpenAsync(address, MaximumBytes, timeout.Token);
        try
        {
            var request = await server;
            var value = await opening;
            listener.Stop();
            await Assert.That(request.StartsWith("GET /object HTTP/1.1\r\n", StringComparison.Ordinal)).IsTrue();
            await Assert.That(request.Contains("Range: bytes=0-0\r\n", StringComparison.OrdinalIgnoreCase)).IsTrue();
            await Assert.That(request.Contains("Accept-Encoding: identity\r\n", StringComparison.OrdinalIgnoreCase)).IsTrue();
            await Assert.That(value.Length).IsEqualTo((long)BodyLength);

            var slice = new byte[SliceLength];
            var read = await value.ReadAsync(1, slice, timeout.Token);
            await Assert.That(read).IsEqualTo(SliceLength);
            await Assert.That(Encoding.ASCII.GetString(slice)).IsEqualTo("ell");
            await using var stream = value.OpenRead();
            var body = new byte[BodyLength];
            await stream.ReadExactlyAsync(body, timeout.Token);
            await Assert.That(Encoding.ASCII.GetString(body)).IsEqualTo("hello");
            await Assert.That(await stream.ReadAsync(body, timeout.Token)).IsEqualTo(0);
        }
        finally
        {
            await timeout.CancelAsync();
            await Task.WhenAll(server, opening);
        }
    }

    /// <summary>Reads one bounded request and responds with a complete close-delimited connection.</summary>
    /// <param name="listener">Started loopback listener.</param>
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

            var response = "HTTP/1.1 200 OK\r\nContent-Length: 5\r\nConnection: close\r\n\r\nhello"u8.ToArray();
            await stream.WriteAsync(response, token);
            return Encoding.ASCII.GetString(buffer, 0, length);
        }

        throw new InvalidDataException("HTTP request headers exceeded the test limit.");
    }
}
