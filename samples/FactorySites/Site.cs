// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Authentication;
using System.Threading.Channels;
using ReactiveDB;

namespace FactorySites;

/// <summary>One durable site. The local command loop serializes operator and subscription writes.</summary>
internal static class Site
{
    /// <summary>Factory production watch.</summary>
    private const string Total = "shift.total";

    /// <summary>Identifier for the second factory.</summary>
    private const int Second = 2;

    /// <summary>Runs the host and outbound subscriptions until quit, cancellation or a terminal error.</summary>
    /// <param name="directory">Local site directory.</param>
    /// <param name="config">Verified neighbours.</param>
    /// <param name="transport">Local identities and TCP connections.</param>
    /// <param name="token">Process shutdown.</param>
    /// <returns>Completion after network shutdown.</returns>
    internal static async Task RunAsync(string directory, SiteConfig config, SiteTransport transport, CancellationToken token)
    {
        const int capacity = 32;
        var path = Path.Combine(directory, $"{config.Role}.dbrx");
        await using var db = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
        await InitializeAsync(db, config.Role, token).ConfigureAwait(false);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var inbox = Channel.CreateBounded<Change>(capacity);
        var workers = new List<Task> { transport.ListenAsync(ready => Endpoint(db, config, ready), config.Listen, stop.Token) };
        foreach (var peer in config.Peers)
        {
            workers.Add(WatchAsync(config.Role, peer, transport, inbox.Writer, stop.Token));
        }

        // A terminal can block on stdin. This reader owns no site resources.
        var inputToken = stop.Token;
        _ = Task.Run(() => InputAsync(inbox.Writer, inputToken), inputToken);
        workers.Add(ProcessAsync(db, config, inbox.Reader, stop.Token));
        _ = await Task.WhenAny(workers).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
        try
        {
            await Task.WhenAll(workers).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The remaining workers stop together.
        }
    }

    /// <summary>Initializes a single shift once, retaining state on subsequent starts.</summary>
    /// <param name="db">Site file.</param>
    /// <param name="role">Local role.</param>
    /// <param name="token">Shutdown signal.</param>
    /// <returns>Initialized state.</returns>
    private static async Task InitializeAsync(DatabaseFile db, string role, CancellationToken token)
    {
        if (db.Current.Version == 0)
        {
            await db.ExecuteSqlAsync("CREATE TABLE production (site INTEGER PRIMARY KEY, units BIGINT, revision BIGINT)", token).ConfigureAwait(false);
        }

        if (await db.Current.QuerySql("SELECT site FROM production", token).AnyAsync(token).ConfigureAwait(false))
        {
            return;
        }

        var sql = role switch
        {
            SiteConfig.Central => "INSERT INTO production VALUES (1, 0, 6), (2, 0, 8)",
            "a" => "INSERT INTO production VALUES (1, 42, 0)",
            _ => "INSERT INTO production VALUES (2, 38, 0)",
        };
        await db.ExecuteSqlAsync(sql, token).ConfigureAwait(false);
    }

    /// <summary>Grants each client exactly one registered query and no remote commands.</summary>
    /// <param name="db">Host database.</param>
    /// <param name="config">Peer grants.</param>
    /// <param name="ready">Disarms the startup deadline on the first authorized operation.</param>
    /// <returns>Server for one inbound connection.</returns>
    private static DatabaseLinkServer Endpoint(DatabaseFile db, SiteConfig config, Action ready)
    {
        var queries = new Dictionary<string, string>();
        var grants = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var peer in config.Peers)
        {
            var name = peer.Role == SiteConfig.Central ? Total : $"settings.{peer.Role}";
            queries[name] = peer.Role switch
            {
                "a" => "SELECT site, revision FROM production WHERE site = 1",
                "b" => "SELECT site, revision FROM production WHERE site = 2",
                _ => "SELECT site, units FROM production",
            };
            grants.Add(peer.Fingerprint, name);
        }

        return new(
            db,
            queries,
            new Dictionary<string, string>(),
            (id, name, _) =>
            {
                var authorized = grants.TryGetValue(id, out var allowed) && name == allowed;
                if (authorized)
                {
                    ready();
                }

                return ValueTask.FromResult(authorized);
            },
            subscriptions: queries.Keys);
    }

    /// <summary>Consumes an initial snapshot and later pushes over a reconnecting authenticated session.</summary>
    /// <param name="role">Local role.</param>
    /// <param name="peer">Publisher.</param>
    /// <param name="transport">Connector.</param>
    /// <param name="writer">Local work queue.</param>
    /// <param name="token">Shutdown signal.</param>
    /// <returns>Watch lifetime.</returns>
    /// <exception cref="InvalidDataException">Unexpected site or value.</exception>
    private static async Task WatchAsync(string role, Peer peer, SiteTransport transport, ChannelWriter<Change> writer, CancellationToken token)
    {
        var collector = role == SiteConfig.Central;
        var name = collector ? Total : $"settings.{role}";
        var site = role == "a" || peer.Role == "a" ? 1 : Second;
        var column = collector ? "units" : "revision";
        var authenticationFailed = 0;
        await using var link = new ReconnectingDatabaseLink(ConnectPeerAsync);

        async Task<DatabaseLinkClient> ConnectPeerAsync(CancellationToken stop)
        {
            try
            {
                return await transport.ConnectAsync(peer, stop).ConfigureAwait(false);
            }
            catch (AuthenticationException error)
            {
                if (Interlocked.Exchange(ref authenticationFailed, 1) == 0)
                {
                    var message = $"{peer.Role} authentication failed: {error.Message} "
                        + "Check certificate name, trust, lifetime and revocation. "
                        + "Retrying this peer with backoff capped at 5 seconds.";
                    await Console.Error.WriteLineAsync(message.AsMemory(), stop).ConfigureAwait(false);
                }

                // Only this outbound handshake is retryable. TLS validation still rejects the peer.
                throw new IOException($"Waiting for a valid certificate from {peer.Role}.", error);
            }
        }

        using var status = link.ConnectionState.Subscribe(new LinkStatus(peer.Role, Console.Error));
        long? last = null;
        await foreach (var result in link.WatchQueryAsync(name, token).ConfigureAwait(false))
        {
            var value = Validate(result, site, column);
            if (Interlocked.Exchange(ref authenticationFailed, 0) == 1)
            {
                await Console.Error.WriteLineAsync($"{peer.Role} authentication recovered. Received a fresh snapshot.".AsMemory(), token).ConfigureAwait(false);
            }

            // A commit to another column can publish the same value. Never echo it back.
            if (last == value)
            {
                continue;
            }

            await writer.WriteAsync(new(null, site, value), token).ConfigureAwait(false);
            last = value;
        }
    }

    /// <summary>Validates the identity and nonnegative result of a fixed query.</summary>
    /// <param name="result">Published rows.</param>
    /// <param name="site">Expected site.</param>
    /// <param name="column">Subscribed column.</param>
    /// <returns>Validated value.</returns>
    /// <exception cref="InvalidDataException">Unexpected site or value.</exception>
    private static long Validate(QueryObservation result, int site, string column)
    {
        var row = result.Rows.Single();
        if (row["site"] is not long source || source != site || row[column] is not long value || value < 0)
        {
            throw new InvalidDataException($"Invalid {column} snapshot for site {site}.");
        }

        return value;
    }

    /// <summary>Accepts local operator commands. A detached process can continue without stdin.</summary>
    /// <param name="writer">Local work queue.</param>
    /// <param name="token">Shutdown signal.</param>
    /// <returns>Input lifetime.</returns>
    private static async Task InputAsync(ChannelWriter<Change> writer, CancellationToken token)
    {
        while (!token.IsCancellationRequested && await Console.In.ReadLineAsync(token).ConfigureAwait(false) is { } line)
        {
            await writer.WriteAsync(new(line.Trim().ToLowerInvariant(), 0, 0), token).ConfigureAwait(false);
        }
    }

    /// <summary>Applies only validated numeric snapshots and predefined local commands.</summary>
    /// <param name="db">Local file.</param>
    /// <param name="config">Local role.</param>
    /// <param name="reader">Serialized changes.</param>
    /// <param name="token">Shutdown signal.</param>
    /// <returns>Command lifetime.</returns>
    private static async Task ProcessAsync(DatabaseFile db, SiteConfig config, ChannelReader<Change> reader, CancellationToken token)
    {
        var central = config.Role == SiteConfig.Central;
        var commands = central ? "approve a, approve b, show, quit" : "produce, show, quit";
        await Console.Out.WriteLineAsync($"{config.Role} on {config.Listen}. Commands: {commands}".AsMemory(), token).ConfigureAwait(false);
        await ShowAsync(db, token).ConfigureAwait(false);
        await foreach (var item in reader.ReadAllAsync(token).ConfigureAwait(false))
        {
            if (item.Command == "quit")
            {
                return;
            }

            var sql = item.Command switch
            {
                null when central => string.Create(CultureInfo.InvariantCulture, $"UPDATE production SET units = {item.Value} WHERE site = {item.Site} AND units <> {item.Value}"),
                null => string.Create(CultureInfo.InvariantCulture, $"UPDATE production SET revision = {item.Value} WHERE site = {item.Site} AND revision < {item.Value}"),
                "produce" when !central => "UPDATE production SET units = units + 1",
                "approve a" when central => "UPDATE production SET revision = revision + 1 WHERE site = 1",
                "approve b" when central => "UPDATE production SET revision = revision + 1 WHERE site = 2",
                "show" => string.Empty,
                _ => null,
            };
            if (sql is null)
            {
                await Console.Out.WriteLineAsync(commands.AsMemory(), token).ConfigureAwait(false);
                continue;
            }

            if (sql.Length != 0)
            {
                await db.ExecuteSqlAsync(sql, token).ConfigureAwait(false);
            }

            await ShowAsync(db, token).ConfigureAwait(false);
        }
    }

    /// <summary>Reads the committed state for the operator.</summary>
    /// <param name="db">Local file.</param>
    /// <param name="token">Shutdown signal.</param>
    /// <returns>Output completion.</returns>
    private static async Task ShowAsync(DatabaseFile db, CancellationToken token)
    {
        var rows = db.Current.QuerySql("SELECT site, units, revision FROM production ORDER BY site", token);
        await foreach (var row in rows.ConfigureAwait(false))
        {
            var message = $"Site {row["site"]}  units={row["units"]}  revision={row["revision"]}";
            await Console.Out.WriteLineAsync(message.AsMemory(), token).ConfigureAwait(false);
        }
    }

    /// <summary>Reports transport changes separately from committed database values.</summary>
    /// <param name="peer">Remote role.</param>
    /// <param name="output">Diagnostic stream.</param>
    private sealed class LinkStatus(string peer, TextWriter output) : IObserver<DatabaseLinkConnectionState>
    {
        /// <summary>Most recent status, to avoid logging every retry.</summary>
        private DatabaseLinkConnectionState? _previous;

        /// <inheritdoc/>
        public void OnNext(DatabaseLinkConnectionState value)
        {
            if (_previous == value)
            {
                return;
            }

            _previous = value;
            output.WriteLine($"{peer} link {value}");
        }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => output.WriteLine(error.Message);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => output.WriteLine($"{peer} link ended");
    }

    /// <summary>One local command or incoming numeric snapshot.</summary>
    /// <param name="Command">Local command, or null for a push.</param>
    /// <param name="Site">Validated site number.</param>
    /// <param name="Value">Pushed units or revision.</param>
    private sealed record Change(string? Command, int Site, long Value);
}
