// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks real wss connections with a private certificate authority and a client certificate.</summary>
public sealed class DatabaseLinkSecureWebSocketTests
{
    /// <summary>Deadline for transport tests.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Registered query.</summary>
    private const string Read = "read";

    /// <summary>A private authority and a client certificate are enough for queries, commands and live results, and the client closes properly.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ServesPrivateAuthority()
    {
        using var deadline = Deadline();
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", deadline.Token);
        await using var host = SecureLinkHost.StartWebSocket(Endpoint(database).ServeWebSocketAsync);
        await using (var client = await host.ConnectWebSocketAsync(deadline.Token))
        {
            await using var watch = client.WatchQueryAsync(Read, deadline.Token).GetAsyncEnumerator(deadline.Token);
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
            await Assert.That(watch.Current.Rows.Length).IsEqualTo(0);
            await Assert.That(Encoding.ASCII.GetString(await client.ExecuteAsync("write", deadline.Token))).IsEqualTo("1");
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
            await Assert.That(watch.Current.Rows.Length).IsEqualTo(1);
        }

        await host.Session(0).WaitAsync(deadline.Token);
    }

    /// <summary>Neither a private authority nor revocation is skipped without a decision of the caller, and an unverified identity is final.</summary>
    /// <param name="hasRoots">Whether the authority of the server is trusted.</param>
    /// <param name="isOnline">Whether the default revocation check is used, which this authority does not offer.</param>
    /// <param name="host">Name in the address. The certificate contains only the first one.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false, "localhost")]
    [Arguments(true, true, "localhost")]
    [Arguments(true, false, "127.0.0.1")]
    public async Task UnverifiedServerIsFinal(bool hasRoots, bool isOnline, string host)
    {
        using var deadline = Deadline();
        var certificates = SharedLinkCertificates.Value;
        await using var server = SecureLinkHost.StartWebSocket(Endpoint(new()).ServeWebSocketAsync);
        X509Certificate2Collection? roots = hasRoots ? [certificates.Root] : null;
        var address = new Uri($"wss://{host}:{server.Port}/link");
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            _ = Interlocked.Increment(ref attempts);
            return isOnline
                ? DatabaseLinkClient.ConnectWebSocketAsync(address, certificates.Client, roots, token)
                : DatabaseLinkClient.ConnectWebSocketAsync(address, certificates.Client, roots, X509RevocationMode.NoCheck, token);
        });
        await Assert.That(async () => await link.ExecuteAsync(Read, deadline.Token)).Throws<WebSocketException>();
        await Assert.That(attempts).IsEqualTo(1);
    }

    /// <summary>A server that does not ask for the client certificate has not authenticated the client, so no request is sent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresMutualAuthentication()
    {
        using var deadline = Deadline();
        var received = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = SecureLinkHost.StartRaw(async (transport, token) =>
        {
            await using var stream = new SslStream(transport);
            await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = SharedLinkCertificates.Value.Server }, token);
            try
            {
                received.SetResult(await stream.ReadAsync(new byte[1], token));
            }
            catch (IOException)
            {
                received.SetResult(0);
            }
        });
        var failure = await Assert.That(async () => await host.ConnectWebSocketAsync(deadline.Token)).Throws<WebSocketException>();
        await Assert.That(failure!.GetBaseException()).IsTypeOf<AuthenticationException>();
        await Assert.That(await received.Task.WaitAsync(deadline.Token)).IsEqualTo(0);
    }

    /// <summary>Certificates are never used for an unprotected address, without a private key or where a browser decides.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsUnusableArguments()
    {
        var certificate = SharedLinkCertificates.Value.Client;
        using var withoutKey = X509CertificateLoader.LoadCertificate(certificate.RawData);
        var secure = new Uri("wss://localhost/link");
        await Assert.That(async () => await DatabaseLinkClient.ConnectWebSocketAsync(new("ws://localhost/link"), certificate, null, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await DatabaseLinkClient.ConnectWebSocketAsync(secure, withoutKey, null, CancellationToken.None)).Throws<ArgumentException>();
        var failure = await Assert.That(async () => await DatabaseLinkClient.ConnectWebSocketAsync(secure, certificate, null, X509RevocationMode.Online, true, CancellationToken.None))
            .Throws<PlatformNotSupportedException>();
        await Assert.That(failure!.Message).Contains("browser");
    }

    /// <summary>Creates operations for the shared client certificate.</summary>
    /// <param name="database">Served database.</param>
    /// <returns>The endpoint.</returns>
    private static DatabaseLinkServer Endpoint(Database database)
    {
        var client = SharedLinkCertificates.Value.Client.GetCertHashString(HashAlgorithmName.SHA256);
        return new(
            database,
            new Dictionary<string, string> { [Read] = "SELECT id FROM items" },
            new Dictionary<string, string> { ["write"] = "INSERT INTO items VALUES (1)" },
            (identity, _, _) => ValueTask.FromResult(identity == client),
            [Read]);
    }

    /// <summary>Creates a bounded test lifetime.</summary>
    /// <returns>Cancellation deadline.</returns>
    private static CancellationTokenSource Deadline() => new(TimeSpan.FromSeconds(TimeoutSeconds));
}
