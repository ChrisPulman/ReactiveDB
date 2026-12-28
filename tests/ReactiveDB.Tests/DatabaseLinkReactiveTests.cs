// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Channels;

namespace ReactiveDB.Tests;

/// <summary>Exercises reactive named operations across mutually authenticated loopback TLS.</summary>
public sealed class DatabaseLinkReactiveTests
{
    /// <summary>Registered mutation name.</summary>
    private const string WriteOperation = "write";

    /// <summary>Expected one-shot row payload.</summary>
    private const string ExpectedRows = "[{\"id\":42}]";

    /// <summary>Trusted fixture insertion statement.</summary>
    private const string InsertSql = "INSERT INTO link_items VALUES (42)";

    /// <summary>Expected inserted identifier.</summary>
    private const long ExpectedId = 42L;

    /// <summary>Bounded test lifetime in seconds.</summary>
    private const int TestTimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Checks independent subscriptions and responses sharing one TLS connection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MultiplexesSubscriptionsAndCommands()
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        await using var host = new Loopback(Endpoint(database));
        await using var client = await host.ConnectAsync(deadline.Token);
        await using var first = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await using var second = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current.Rows.Length).IsEqualTo(0);
        await Assert.That(second.Current.Version).IsEqualTo(first.Current.Version);
        await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync(WriteOperation, deadline.Token))).IsEqualTo("1");
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current.Rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToInt64(first.Current.Rows[0]["id"])).IsEqualTo(ExpectedId);
        await Assert.That(first.Current.Version).IsEqualTo(database.Current.Version);
        await Assert.That(second.Current.Version).IsEqualTo(first.Current.Version);
        await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("read", deadline.Token))).IsEqualTo(ExpectedRows);
    }

    /// <summary>Checks independent TLS clients receive commits and remain isolated on disconnect.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublishesAcrossIndependentClients()
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        await using var host = new Loopback(Endpoint(database));
        await using var second = await host.ConnectAsync(deadline.Token);
        await using var secondWatch = second.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await secondWatch.MoveNextAsync()).IsTrue();
        await using (var first = await host.ConnectAsync(deadline.Token))
        {
            await using var firstWatch = first.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
            await Assert.That(await firstWatch.MoveNextAsync()).IsTrue();
            _ = await first.ExecuteAsync(WriteOperation, deadline.Token);
            await Assert.That(await firstWatch.MoveNextAsync()).IsTrue();
            await Assert.That(await secondWatch.MoveNextAsync()).IsTrue();
            await Assert.That(secondWatch.Current.Rows.Length).IsEqualTo(1);
            await Assert.That(secondWatch.Current.Version).IsEqualTo(firstWatch.Current.Version);
        }

        _ = await database.ExecuteSqlAsync("DELETE FROM link_items", deadline.Token);
        await Assert.That(await secondWatch.MoveNextAsync()).IsTrue();
        await Assert.That(secondWatch.Current.Rows.Length).IsEqualTo(0);
        await Assert.That(secondWatch.Current.Version).IsEqualTo(database.Current.Version);
        await Assert.That(Encoding.UTF8.GetString(await second.ExecuteAsync("read", deadline.Token))).IsEqualTo("[]");
    }

    /// <summary>Checks one failed operation leaves valid subscriptions and requests usable.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task IsolatesOperationErrorsFromValidWatch()
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        var commands = Commands();
        commands["broken"] = "INSERT INTO missing_link_table VALUES (1)";
        var endpoint = new DatabaseLinkServer(database, Queries(), commands, static (_, _, _) => ValueTask.FromResult(true), ["read"]);
        await using var host = new Loopback(endpoint);
        await using var client = await host.ConnectAsync(deadline.Token);
        await using var watch = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(async () => await client.ExecuteAsync("broken", deadline.Token)).Throws<InvalidOperationException>();
        await Assert.That(database.Current.Version).IsEqualTo(watch.Current.Version);
        _ = await client.ExecuteAsync(WriteOperation, deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Rows.Length).IsEqualTo(1);
        await Assert.That(watch.Current.Version).IsEqualTo(database.Current.Version);
        await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("read", deadline.Token))).IsEqualTo(ExpectedRows);
    }

    /// <summary>Checks observable disposal leaves the other subscriber and command channel usable.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ObservableDisposalPreservesOtherSubscriptions()
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        await using var host = new Loopback(Endpoint(database));
        await using var client = await host.ConnectAsync(deadline.Token);
        var observer = new ObservationSink();
        await using var watch = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        using (client.ObserveQuery("read", deadline.Token).Subscribe(observer))
        {
            var initial = await observer.Values.Reader.ReadAsync(deadline.Token);
            await Assert.That(initial.Rows.Length).IsEqualTo(0);
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
        }

        _ = await client.ExecuteAsync(WriteOperation, deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Rows.Length).IsEqualTo(1);
        await Assert.That(observer.Values.Reader.TryRead(out _)).IsFalse();
        await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("read", deadline.Token))).IsEqualTo(ExpectedRows);
    }

    /// <summary>Checks an enumerator unsubscribe does not terminate the session.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EnumeratorDisposalPreservesCommandChannel()
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        await using var host = new Loopback(Endpoint(database));
        await using var client = await host.ConnectAsync(deadline.Token);
        await using (var watch = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token))
        {
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
        }

        _ = await client.ExecuteAsync(WriteOperation, deadline.Token);
        await using var replacement = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await replacement.MoveNextAsync()).IsTrue();
        await Assert.That(replacement.Current.Rows.Length).IsEqualTo(1);
        await Assert.That(replacement.Current.Version).IsEqualTo(database.Current.Version);
    }

    /// <summary>Checks unknown operations and commands cannot become subscriptions.</summary>
    /// <param name="operation">Rejected operation name.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("missing")]
    [Arguments(WriteOperation)]
    [Arguments("private")]
    public async Task DeniesUnregisteredSubscriptions(string operation)
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        await using var host = new Loopback(Endpoint(database));
        await using var client = await host.ConnectAsync(deadline.Token);
        await using var denied = client.WatchQueryAsync(operation, deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(async () => await denied.MoveNextAsync()).Throws<UnauthorizedAccessException>();
        await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("private", deadline.Token))).IsEqualTo("[{\"id\":1}]");
        await Assert.That(database.Current.Version).IsEqualTo(1L);
    }

    /// <summary>Checks per-publication authorization revocation terminates a subscription.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RevocationPreventsFurtherSnapshots()
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        var allowed = 1;
        var endpoint = new DatabaseLinkServer(database, Queries(), Commands(), (_, _, _) => ValueTask.FromResult(Volatile.Read(ref allowed) == 1), ["read"]);
        await using var host = new Loopback(endpoint);
        await using var client = await host.ConnectAsync(deadline.Token);
        await using var watch = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        _ = Interlocked.Exchange(ref allowed, 0);
        _ = await database.ExecuteSqlAsync(InsertSql, deadline.Token);
        await Assert.That(async () => await watch.MoveNextAsync()).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Checks cancellation terminates a pending subscription read.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancelsPendingSubscriptionWithoutClosingSession()
    {
        using var deadline = Deadline();
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        var database = await CreateAsync(deadline.Token);
        await using var host = new Loopback(Endpoint(database));
        await using var client = await host.ConnectAsync(deadline.Token);
        await using var watch = client.WatchQueryAsync("read", canceled.Token).GetAsyncEnumerator(canceled.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var pending = watch.MoveNextAsync().AsTask();
        await canceled.CancelAsync();
        await Assert.That(async () => await pending).Throws<OperationCanceledException>();
        await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync("read", deadline.Token))).IsEqualTo("[]");
    }

    /// <summary>Checks a reactive endpoint also serves V1 one-shot request/response sessions.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PreservesVersionOneOneShotClients()
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        await using var host = new Loopback(Endpoint(database));
        await using var oneShot = await host.ConnectAsync(deadline.Token, reactive: false);
        await using var watch = oneShot.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(async () => await watch.MoveNextAsync()).Throws<NotSupportedException>();
        _ = await oneShot.ExecuteAsync(WriteOperation, deadline.Token);
        await Assert.That(Encoding.UTF8.GetString(await oneShot.ExecuteAsync("read", deadline.Token))).IsEqualTo(ExpectedRows);
    }

    /// <summary>Checks a one-shot endpoint rejects reactive capability negotiation over TLS.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsUnsupportedReactiveCapability()
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        var endpoint = new DatabaseLinkServer(database, Queries(), Commands(), static (_, _, _) => ValueTask.FromResult(true));
        await using var host = new Loopback(endpoint);
        await Assert.That(async () =>
        {
            await using var client = await host.ConnectAsync(deadline.Token);
        }).Throws<NotSupportedException>();
        await Assert.That(database.Current.Version).IsEqualTo(1L);
        await using var oneShot = await host.ConnectAsync(deadline.Token, reactive: false);
        await Assert.That(Encoding.UTF8.GetString(await oneShot.ExecuteAsync("read", deadline.Token))).IsEqualTo("[]");
    }

    /// <summary>Checks file-backed subscriptions observe committed commands and survive reopening.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublishesDurableFileCommits()
    {
        using var deadline = Deadline();
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())).FullName;
        var path = Path.Combine(directory, "reactive.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), deadline.Token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE link_items (id INTEGER PRIMARY KEY)", deadline.Token);
                await using var host = new Loopback(new(database, Queries(), Commands(), static (_, _, _) => ValueTask.FromResult(true), ["read"]));
                await using var client = await host.ConnectAsync(deadline.Token);
                await using var watch = client.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
                await Assert.That(await watch.MoveNextAsync()).IsTrue();
                _ = await client.ExecuteAsync(WriteOperation, deadline.Token);
                await Assert.That(await watch.MoveNextAsync()).IsTrue();
                await Assert.That(watch.Current.Version).IsEqualTo(database.Current.Version);
                await Assert.That(watch.Current.Rows.Length).IsEqualTo(1);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), deadline.Token);
            await using var recoveredHost = new Loopback(new(recovered, Queries(), Commands(), static (_, _, _) => ValueTask.FromResult(true), ["read"]));
            await using var recoveredClient = await recoveredHost.ConnectAsync(deadline.Token);
            await using var recoveredWatch = recoveredClient.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
            await Assert.That(await recoveredWatch.MoveNextAsync()).IsTrue();
            await Assert.That(Convert.ToInt64(recoveredWatch.Current.Rows[0]["id"])).IsEqualTo(ExpectedId);
            await Assert.That(recoveredWatch.Current.Version).IsEqualTo(recovered.Current.Version);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Checks recovery starts with a fresh committed snapshot after transport loss.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReconnectsSubscriptionAfterTransportLoss()
    {
        using var deadline = Deadline();
        var database = await CreateAsync(deadline.Token);
        await using var host = new Loopback(Endpoint(database));
        await using var link = new ReconnectingDatabaseLink(token => host.ConnectAsync(token));
        await using var watch = link.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Rows.Length).IsEqualTo(0);
        host.Disconnect();
        _ = await database.ExecuteSqlAsync(InsertSql, deadline.Token);
        do
        {
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
        }
        while (watch.Current.Version < database.Current.Version);

        await Assert.That(watch.Current.Rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToInt64(watch.Current.Rows[0]["id"])).IsEqualTo(ExpectedId);
        await Assert.That(Encoding.UTF8.GetString(await link.ExecuteAsync("read", deadline.Token))).IsEqualTo(ExpectedRows);
    }

    /// <summary>Creates a bounded test lifetime.</summary>
    /// <returns>Cancellation deadline.</returns>
    private static CancellationTokenSource Deadline() => new(TimeSpan.FromSeconds(TestTimeoutSeconds));

    /// <summary>Creates the initial table.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Initialized database.</returns>
    private static async Task<Database> CreateAsync(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE link_items (id INTEGER PRIMARY KEY)", token);
        return database;
    }

    /// <summary>Creates registered queries.</summary>
    /// <returns>Trusted names and SQL.</returns>
    private static Dictionary<string, string> Queries() => new() { ["read"] = "SELECT id FROM link_items", ["private"] = "SELECT 1 AS id" };

    /// <summary>Creates registered commands.</summary>
    /// <returns>Trusted names and SQL.</returns>
    private static Dictionary<string, string> Commands() => new() { [WriteOperation] = InsertSql };

    /// <summary>Creates a reactive endpoint.</summary>
    /// <param name="database">Host-owned database.</param>
    /// <returns>Allowlisted endpoint.</returns>
    private static DatabaseLinkServer Endpoint(Database database) => new(database, Queries(), Commands(), static (_, _, _) => ValueTask.FromResult(true), ["read"]);

    /// <summary>Owns real TCP sockets, test PKI, and all server task lifetimes.</summary>
    /// <param name="endpoint">Named operation endpoint to serve.</param>
    internal sealed class Loopback(DatabaseLinkServer endpoint) : IAsyncDisposable
    {
        /// <summary>Private certificate hierarchy.</summary>
        private readonly DatabaseLinkTests.Certificates _certificates = new(TimeProvider.System);

        /// <summary>Server shutdown signal.</summary>
        private readonly CancellationTokenSource _shutdown = new();

        /// <summary>Owned connected sockets.</summary>
        private readonly List<TcpClient> _sockets = [];

        /// <summary>Observed server tasks.</summary>
        private readonly List<Task> _servers = [];

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            await _shutdown.CancelAsync();
            foreach (var socket in _sockets)
            {
                socket.Dispose();
            }

            foreach (var server in _servers)
            {
                try
                {
                    await server;
                }
                catch (IOException)
                {
                    // Closing a test-owned TCP transport terminates its serve loop.
                }
                catch (OperationCanceledException)
                {
                    // Host shutdown intentionally cancels outstanding reads.
                }
                catch (ObjectDisposedException)
                {
                    // A socket can close concurrently with its canceled read.
                }
            }

            _shutdown.Dispose();
            _certificates.Dispose();
        }

        /// <summary>Connects a real mutual-TLS session.</summary>
        /// <param name="token">Handshake deadline.</param>
        /// <param name="reactive">Whether to negotiate the V1 reactive capability.</param>
        /// <returns>Authenticated client.</returns>
        internal async Task<DatabaseLinkClient> ConnectAsync(CancellationToken token, bool reactive = true)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var socket = new TcpClient();
            _sockets.Add(socket);
            await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
            var accepted = await listener.AcceptTcpClientAsync(token);
            _sockets.Add(accepted);
            _servers.Add(endpoint.ServeAsync(accepted.GetStream(), _certificates.Server, [_certificates.Root], X509RevocationMode.NoCheck, _shutdown.Token));
            return reactive
                ? await DatabaseLinkClient.ConnectReactiveAsync(socket.GetStream(), "localhost", _certificates.Client, [_certificates.Root], X509RevocationMode.NoCheck, token)
                : await DatabaseLinkClient.ConnectAsync(socket.GetStream(), "localhost", _certificates.Client, [_certificates.Root], X509RevocationMode.NoCheck, token);
        }

        /// <summary>Interrupts the established transport without stopping future connections.</summary>
        internal void Disconnect()
        {
            foreach (var socket in _sockets.ToArray())
            {
                socket.Dispose();
            }
        }
    }

    /// <summary>Captures observable notifications with asynchronous waits.</summary>
    private sealed class ObservationSink : IObserver<QueryObservation>
    {
        /// <summary>Gets captured observations.</summary>
        internal Channel<QueryObservation> Values { get; } = Channel.CreateUnbounded<QueryObservation>();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => Values.Writer.TryComplete();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => Values.Writer.TryComplete(error);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(QueryObservation value) => Values.Writer.TryWrite(value);
    }
}
