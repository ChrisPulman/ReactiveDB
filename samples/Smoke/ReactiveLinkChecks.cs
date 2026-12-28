// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks one reactive link over mutual TLS on loopback in the published application.</summary>
internal static class ReactiveLinkChecks
{
    /// <summary>Observed query.</summary>
    private const string Query = "items.count";

    /// <summary>Command that changes its result.</summary>
    private const string Command = "items.add";

    /// <summary>Longest run in seconds.</summary>
    private const int TimeoutSeconds = 30;

    /// <summary>Watches a query, runs a command on the same connection and receives the new rows.</summary>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">The link did not deliver the committed rows.</exception>
    internal static async Task VerifyAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var token = deadline.Token;
        using var key = RSA.Create();
        using var root = Issue("CN=Smoke root", key, null);
        using var serverKey = RSA.Create();
        using var issuedServer = Issue("CN=localhost", serverKey, root);
        using var server = Load(issuedServer, serverKey);
        using var clientKey = RSA.Create();
        using var issuedClient = Issue("CN=Smoke client", clientKey, root);
        using var client = Load(issuedClient, clientKey);
        var trusted = client.GetCertHashString(HashAlgorithmName.SHA256);
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", token).ConfigureAwait(false);
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string> { [Query] = "SELECT count(*) AS n FROM items" },
            new Dictionary<string, string> { [Command] = "INSERT INTO items VALUES (1)" },
            (fingerprint, _, _) => ValueTask.FromResult(string.Equals(fingerprint, trusted, StringComparison.Ordinal)),
            subscriptions: [Query]);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token).ConfigureAwait(false);
        using var accepted = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
        await Task.WhenAll(
            ServeAsync(endpoint, accepted, server, root, token),
            WatchAsync(socket, client, root, token)).ConfigureAwait(false);
    }

    /// <summary>Serves the client until it leaves.</summary>
    /// <param name="endpoint">Shared operations.</param>
    /// <param name="accepted">Accepted connection.</param>
    /// <param name="certificate">Server identity.</param>
    /// <param name="root">Trusted root.</param>
    /// <param name="token">Deadline.</param>
    /// <returns>Session completion.</returns>
    private static async Task ServeAsync(DatabaseLinkServer endpoint, TcpClient accepted, X509Certificate2 certificate, X509Certificate2 root, CancellationToken token)
    {
        try
        {
            await endpoint.ServeAsync(accepted.GetStream(), certificate, [root], X509RevocationMode.NoCheck, token).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The client closed the session.
        }
    }

    /// <summary>Watches the query while a command changes its result.</summary>
    /// <param name="socket">Connected transport.</param>
    /// <param name="certificate">Client identity.</param>
    /// <param name="root">Trusted root.</param>
    /// <param name="token">Deadline.</param>
    /// <returns>Verification completion.</returns>
    private static async Task WatchAsync(TcpClient socket, X509Certificate2 certificate, X509Certificate2 root, CancellationToken token)
    {
        await using var link = await DatabaseLinkClient.ConnectReactiveAsync(socket.GetStream(), "localhost", certificate, [root], X509RevocationMode.NoCheck, token).ConfigureAwait(false);
        await using var watch = link.WatchQueryAsync(Query, token).GetAsyncEnumerator(token);
        await ExpectAsync(watch, 0).ConfigureAwait(false);
        _ = await link.ExecuteAsync(Command, token).ConfigureAwait(false);
        await ExpectAsync(watch, 1).ConfigureAwait(false);
    }

    /// <summary>Checks the next pushed count.</summary>
    /// <param name="watch">Observation.</param>
    /// <param name="expected">Expected count.</param>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">The count is missing or different.</exception>
    private static async Task ExpectAsync(IAsyncEnumerator<QueryObservation> watch, long expected)
    {
        if (!await watch.MoveNextAsync().ConfigureAwait(false) || watch.Current.Rows[0]["n"] is not long count || count != expected)
        {
            throw new InvalidOperationException("The reactive link did not deliver the committed rows.");
        }
    }

    /// <summary>Issues a certificate for this run only.</summary>
    /// <param name="subject">Subject name.</param>
    /// <param name="key">Key of the subject.</param>
    /// <param name="issuer">Issuing root, or null for the root itself.</param>
    /// <returns>The certificate, with its key when it is the root.</returns>
    private static X509Certificate2 Issue(string subject, RSA key, X509Certificate2? issuer)
    {
        const string serverUsage = "1.3.6.1.5.5.7.3.1";
        const string clientUsage = "1.3.6.1.5.5.7.3.2";
        const int serialLength = 16;
        var now = TimeProvider.System.GetUtcNow();
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(issuer is null, false, 0, true));
        if (issuer is null)
        {
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            return request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        }

        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new(serverUsage), new(clientUsage)], false));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        return request.Create(issuer, now.AddHours(-1), now.AddHours(1), RandomNumberGenerator.GetBytes(serialLength));
    }

    /// <summary>Loads a certificate with a key that the Windows TLS provider can use.</summary>
    /// <param name="certificate">Issued certificate.</param>
    /// <param name="key">Its key.</param>
    /// <returns>The certificate with its key.</returns>
    private static X509Certificate2 Load(X509Certificate2 certificate, RSA key)
    {
        using var combined = certificate.CopyWithPrivateKey(key);
        var exported = combined.Export(X509ContentType.Pkcs12);
        try
        {
            return X509CertificateLoader.LoadPkcs12(exported, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(exported);
        }
    }
}
