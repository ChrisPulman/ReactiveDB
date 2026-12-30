// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>An in-memory database that is shared on this computer with certificates of its own authority.</summary>
internal sealed class LinkFixture : IAsyncDisposable
{
    /// <summary>Days for which clients are valid.</summary>
    private const int ClientDays = 30;

    /// <summary>Longest wait for a request.</summary>
    private static readonly TimeSpan Limit = TestHangGuard.Duration;

    /// <summary>Time between two looks at the requests.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(5);

    /// <summary>Authority of both sides.</summary>
    private readonly X509Certificate2 _authority = LinkIssuer.CreateAuthority("Test authority", TimeProvider.System.GetUtcNow());

    /// <summary>Clients known to the server.</summary>
    private readonly List<SharedClient> _clients = [];

    /// <summary>Initializes a new instance of the <see cref="LinkFixture"/> class.</summary>
    /// <param name="database">Shared database.</param>
    private LinkFixture(IDataSession database) => Database = database;

    /// <summary>Gets the shared database.</summary>
    internal IDataSession Database { get; }

    /// <summary>Gets the requests of clients.</summary>
    internal LinkActivity Activity { get; } = new();

    /// <summary>Gets the running server.</summary>
    internal LinkHost Host { get; private set; } = null!;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        await Database.DisposeAsync();
        Activity.Dispose();
        _authority.Dispose();
    }

    /// <summary>Creates and shares a database.</summary>
    /// <param name="sql">Script that fills it, or an empty string.</param>
    /// <param name="operations">Shared operations.</param>
    /// <returns>The running fixture.</returns>
    internal static async Task<LinkFixture> StartAsync(string sql, params SharedOperation[] operations)
    {
        var fixture = new LinkFixture(SourceFactory.CreateMemory(1));
        if (sql.Length > 0)
        {
            _ = await fixture.Database.ExecuteAsync(sql, CancellationToken.None);
        }

        fixture.Start(0, operations);
        return fixture;
    }

    /// <summary>Starts the server, also again after it was stopped.</summary>
    /// <param name="port">Port, or 0 for any.</param>
    /// <param name="operations">Shared operations.</param>
    internal void Start(int port, params SharedOperation[] operations) => Host = LinkHost.Start(
        Database,
        new(IPAddress.Loopback, port),
        LinkIssuer.IssueServer(_authority, "server", [LinkAddresses.Localhost], TimeProvider.System.GetUtcNow()),
        [X509CertificateLoader.LoadCertificate(_authority.RawData)],
        new(operations, _clients),
        Activity);

    /// <summary>Creates what the connections of a server share, for a test that serves them itself.</summary>
    /// <param name="rules">Operations and clients.</param>
    /// <returns>The context, which owns its certificates.</returns>
    internal LinkHostContext CreateContext(LinkRules rules) => new(
        Database,
        LinkIssuer.IssueServer(_authority, "server", [LinkAddresses.Localhost], TimeProvider.System.GetUtcNow()),
        [X509CertificateLoader.LoadCertificate(_authority.RawData)],
        Activity,
        new(1)) { Rules = rules };

    /// <summary>Issues a certificate for a new client.</summary>
    /// <param name="name">Name.</param>
    /// <param name="allowed">Allowed operations, or null for all.</param>
    /// <returns>The client and its certificate.</returns>
    internal (SharedClient Client, LinkIdentity Identity) Invite(string name, string[]? allowed = null)
    {
        var now = TimeProvider.System.GetUtcNow();
        var certificate = LinkIssuer.IssueClient(_authority, name, ClientDays, now);
        var client = new SharedClient(name, LinkFingerprint.Of(certificate), now, certificate.NotAfter) { Allowed = allowed };
        _clients.Add(client);
        return (client, new(certificate, [X509CertificateLoader.LoadCertificate(_authority.RawData)]));
    }

    /// <summary>Withdraws or restores the access of a client and applies the operations.</summary>
    /// <param name="client">Client.</param>
    /// <param name="operations">Shared operations.</param>
    internal void Revoke(SharedClient client, params SharedOperation[] operations)
    {
        _clients[_clients.IndexOf(client)] = client with { IsRevoked = true };
        Host.Update(new(operations, _clients));
    }

    /// <summary>Applies the operations to the running server.</summary>
    /// <param name="operations">Shared operations.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Update(params SharedOperation[] operations) => Host.Update(new(operations, _clients));

    /// <summary>Connects a client.</summary>
    /// <param name="identity">Certificate, owned by the session.</param>
    /// <returns>The remote session.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<LinkSession> ConnectAsync(LinkIdentity identity) => LinkSession.OpenAsync(new("Shop", [LinkAddresses.Localhost], Host.Port), identity, CancellationToken.None);

    /// <summary>Lists the results in the order of the requests. The server notes a request after its answer was sent.</summary>
    /// <param name="expected">Parts of requests. The wait ends when all of them were noted.</param>
    /// <returns>Client, operation, rows and result of each request.</returns>
    internal async Task<string[]> RequestsAsync(params string[] expected)
    {
        using var limit = new CancellationTokenSource(Limit);
        using var timer = new PeriodicTimer(Interval);
        while (true)
        {
            var calls = Activity.Latest();
            Array.Reverse(calls);
            var requests = Array.ConvertAll(calls, static call => $"{call.Client}|{call.Operation}|{call.Rows}|{call.Result}");
            if (Array.TrueForAll(expected, part => Array.Exists(requests, request => request.Contains(part, StringComparison.Ordinal))))
            {
                return requests;
            }

            _ = await timer.WaitForNextTickAsync(limit.Token);
        }
    }
}
