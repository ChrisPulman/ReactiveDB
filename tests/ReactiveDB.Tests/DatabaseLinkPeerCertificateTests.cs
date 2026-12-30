// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.Tests;

/// <summary>Checks who releases the certificate of a client.</summary>
public sealed class DatabaseLinkPeerCertificateTests
{
    /// <summary>Deadline for transport tests.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>The server releases the certificate of its client after the stream, in both modes.</summary>
    /// <param name="isReactive">Whether the client negotiates a reactive session.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReleasesClientCertificateAfterStream(bool isReactive)
    {
        const string query = "read";
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var certificates = SharedLinkCertificates.Value;
        var endpoint = new DatabaseLinkServer(
            new Database(),
            new Dictionary<string, string> { [query] = "SELECT 1 AS n" },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true),
            [query]);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, deadline.Token);
        var serving = ServeAsync(listener.AcceptSocketAsync, endpoint, deadline.Token);
        await using (var link = isReactive
            ? await DatabaseLinkClient.ConnectReactiveAsync(client.GetStream(), "localhost", certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, deadline.Token)
            : await DatabaseLinkClient.ConnectAsync(client.GetStream(), "localhost", certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, deadline.Token))
        {
            _ = await link.ExecuteAsync(query, deadline.Token);
        }

        var transport = await serving;
        await Assert.That(transport.WasUsable).IsTrue();
        await Assert.That(transport.Certificate!.Handle).IsEqualTo(IntPtr.Zero);
    }

    /// <summary>Serves one connection until its client leaves.</summary>
    /// <param name="accept">Accepts the connection.</param>
    /// <param name="endpoint">Named operations.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>The closed transport with the certificate of the client.</returns>
    private static async Task<ObservedStream> ServeAsync(Func<CancellationToken, ValueTask<Socket>> accept, DatabaseLinkServer endpoint, CancellationToken token)
    {
        var certificates = SharedLinkCertificates.Value;
        var transport = new ObservedStream(await accept(token));
        var stream = await DatabaseLinkTls.AcceptAsync(transport, certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, token);
        transport.Certificate = stream.RemoteCertificate;

        // Depending on the system, the client leaves with an end of the stream or a reset.
        await Assert.That(async () => await endpoint.ServeOwnedAsync(Task.FromResult(stream), token)).Throws<IOException>();
        return transport;
    }

    /// <summary>Records whether the certificate still existed when the TLS stream closed its transport.</summary>
    /// <param name="socket">Owned socket.</param>
    private sealed class ObservedStream(Socket socket) : NetworkStream(socket, true)
    {
        /// <summary>Gets or sets the certificate of the client.</summary>
        internal X509Certificate? Certificate { get; set; }

        /// <summary>Gets a value indicating whether the certificate existed at the first close, or null before it.</summary>
        internal bool? WasUsable { get; private set; }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            WasUsable ??= Certificate is not null && Certificate.Handle != IntPtr.Zero;
            base.Dispose(disposing);
        }
    }
}
