// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.Sync;

namespace ReactiveDB.Tests;

/// <summary>Verifies the paged transfer between stores over mutually authenticated V1 links.</summary>
public sealed class SyncLinkServerTests
{
    /// <summary>Base name of the operations.</summary>
    private const string Operation = "factory.changes";

    /// <summary>Key that both replicas edit again and again.</summary>
    private const string SharedKey = "shared";

    /// <summary>Name of one replica.</summary>
    private const string LeftName = "one";

    /// <summary>Name of the other replica.</summary>
    private const string RightName = "two";

    /// <summary>Name of a served store.</summary>
    private const string SourceName = "origin";

    /// <summary>Sample opaque value.</summary>
    private const string SampleValue = "content";

    /// <summary>Edits of each replica, more than one page.</summary>
    private const int Edits = 1100;

    /// <summary>Two replicas edit offline, exchange everything in both directions despite an interruption, and keep it after a restart.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OfflineReplicasExchangeLongHistories()
    {
        const int interruptedRequest = 3;
        using var files = new Files();
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        var token = deadline.Token;
        var (leftId, rightId) = (Guid.NewGuid(), Guid.NewGuid());
        KeyValuePair<string, SyncChange>[] winners;
        await using (var left = await SyncStore.OpenAsync(files.Path(LeftName), leftId, token))
        await using (var right = await SyncStore.OpenAsync(files.Path(RightName), rightId, token))
        {
            await Task.WhenAll(EditAsync(left, LeftName, token), EditAsync(right, RightName, token));
            Loopback? leftHost = null;
            var requests = 0;
            await using var host = leftHost = new(left.CreatePagedServer(Operation, (_, _, _) =>
            {
                // Request 1 observes the positions, 2 reads the first page, and the connection ends during 3.
                requests++;
                if (requests == interruptedRequest)
                {
                    leftHost!.Disconnect();
                }

                return ValueTask.FromResult(true);
            }));
            await using var rightHost = new Loopback(right.CreatePagedServer(Operation, Allow));
            await using (var toLeft = new ReconnectingDatabaseLink(host.ConnectAsync))
            await using (var toRight = new ReconnectingDatabaseLink(rightHost.ConnectAsync))
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
                var pulls = Task.WhenAll(right.PullAsync(toLeft, Operation, stop.Token), left.PullAsync(toRight, Operation, stop.Token));
                await WaitForCountAsync(left, Edits + Edits, token);
                await WaitForCountAsync(right, Edits + Edits, token);
                _ = await left.SetAsync(SharedKey, "online", token);
                await WaitForCountAsync(right, Edits + Edits + 1, token);
                await stop.CancelAsync();
                await Assert.That(async () => await pulls).Throws<OperationCanceledException>();
            }

            await Assert.That(host.Connections).IsGreaterThan(1);
            await Assert.That(new HashSet<SyncChange>(left.Export()).SetEquals(right.Export())).IsTrue();
            winners = [.. left.Snapshot()];
            await Assert.That(left.Snapshot()[SharedKey].Value).IsEqualTo("online");
        }

        foreach (var (name, replica) in ((string, Guid)[])[(LeftName, leftId), (RightName, rightId)])
        {
            await using var reopened = await SyncStore.OpenAsync(files.Path(name), replica, token);
            await Assert.That(reopened.Export().Length).IsEqualTo(Edits + Edits + 1);
            await Assert.That(new HashSet<KeyValuePair<string, SyncChange>>(reopened.Snapshot()).SetEquals(winners)).IsTrue();
        }
    }

    /// <summary>A WebSocket host serves a history of more than one page, and later changes, to a principal that its policy knows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WebSocketHostServesLongHistories()
    {
        const int first = 40;
        using var files = new Files();
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        var token = deadline.Token;
        await using var source = await SyncStore.OpenAsync(files.Path(SourceName), Guid.NewGuid(), token);
        await using var copy = await SyncStore.OpenAsync(files.Path("copy"), Guid.NewGuid(), token);
        await EditAsync(source, SourceName, token);
        var changes = source.Export().Length;
        for (var index = 0; index < first; index++)
        {
            _ = await source.SetAsync(SharedKey, SampleValue, token);
        }

        var client = SharedLinkCertificates.Value.Client.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256);
        var permitted = 1;
        var server = source.CreatePagedServer(Operation, (identity, name, _) => ValueTask.FromResult(identity == client && name == Operation && Volatile.Read(ref permitted) == 1));
        await using var host = SecureLinkHost.StartWebSocket(server.ServeWebSocketAsync);
        await using (var link = new ReconnectingDatabaseLink(host.ConnectWebSocketAsync))
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            var pull = copy.PullAsync(link, Operation, stop.Token);
            await WaitForCountAsync(copy, changes + first, token);
            await Assert.That(changes + first).IsGreaterThan(Edits);
            _ = await source.SetAsync(SharedKey, "live", token);
            await WaitForCountAsync(copy, changes + first + 1, token);
            await stop.CancelAsync();
            await Assert.That(async () => await pull).Throws<OperationCanceledException>();

            var firstPage = SyncPages.Decode(await link.ExecuteAsync(SyncPages.PageName(Operation, source.Replica, 0), token), source.Replica, 0);
            await Assert.That(firstPage.Length).IsEqualTo(SyncPages.MaximumChanges);
            var expected = source.Export().Sort(static (x, y) => x.Sequence.CompareTo(y.Sequence));
            await Assert.That(firstPage.AsSpan().SequenceEqual(expected.AsSpan(0, firstPage.Length))).IsTrue();
            var next = SyncPages.PageName(Operation, source.Replica, firstPage[^1].Sequence);
            Volatile.Write(ref permitted, 0);
            await Assert.That(async () => await link.ExecuteAsync(next, token)).Throws<UnauthorizedAccessException>();
            Volatile.Write(ref permitted, 1);
            var lastPage = SyncPages.Decode(await link.ExecuteAsync(next, token), source.Replica, firstPage[^1].Sequence);
            await Assert.That(lastPage.AsSpan().SequenceEqual(expected.AsSpan()[firstPage.Length..])).IsTrue();
            var actual = copy.Export().Sort(static (x, y) => x.Sequence.CompareTo(y.Sequence));
            await Assert.That(actual.AsSpan().SequenceEqual(expected.AsSpan())).IsTrue();
        }

        await Assert.That(copy.Snapshot()[SharedKey].Value).IsEqualTo("live");
    }

    /// <summary>A direct link imports the history until its connection ends.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DirectLinkImportsUntilItEnds()
    {
        using var files = new Files();
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        var token = deadline.Token;
        await using var source = await SyncStore.OpenAsync(files.Path(SourceName), Guid.NewGuid(), token);
        await using var copy = await SyncStore.OpenAsync(files.Path("copy"), Guid.NewGuid(), token);
        _ = await source.SetAsync(SharedKey, SampleValue, token);
        await using var host = new Loopback(source.CreatePagedServer(Operation, Allow));
        await using var link = await host.ConnectAsync(token);
        var pull = copy.PullAsync(link, Operation, token);
        await WaitForCountAsync(copy, 1, token);
        host.Disconnect();
        await Assert.That(async () => await pull).Throws<IOException>();
        await Assert.That(copy.Snapshot()[SharedKey].Value).IsEqualTo(SampleValue);
    }

    /// <summary>The host policy sees the base name for each part of the transfer, and names outside the transfer never reach it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HostPolicyDecides()
    {
        using var files = new Files();
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        var token = deadline.Token;
        await using var source = await SyncStore.OpenAsync(files.Path(SourceName), Guid.NewGuid(), token);
        await using var copy = await SyncStore.OpenAsync(files.Path("copy"), Guid.NewGuid(), token);
        _ = await source.SetAsync(SharedKey, "secret", token);
        var names = new List<string>();
        await using (var host = new Loopback(source.CreatePagedServer(Operation, (_, name, _) =>
        {
            names.Add(name);
            return ValueTask.FromResult(false);
        })))
        await using (var link = await host.ConnectAsync(token))
        {
            await Assert.That(async () => await copy.PullAsync(link, "other", token)).Throws<UnauthorizedAccessException>();
            await Assert.That(names).IsEmpty();
            await Assert.That(async () => await copy.PullAsync(link, Operation, token)).Throws<UnauthorizedAccessException>();
            await Assert.That(async () => await link.ExecuteAsync(SyncPages.PageName(Operation, source.Replica, 0), token)).Throws<UnauthorizedAccessException>();
        }

        await Assert.That(names).IsEquivalentTo((string[])[Operation, Operation]);
        await Assert.That(copy.Export()).IsEmpty();
    }

    /// <summary>A peer of an earlier version receives the complete history up to its limit, and an error above it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlierPeerReceivesCompleteHistory()
    {
        using var files = new Files();
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        var token = deadline.Token;
        await using var source = await SyncStore.OpenAsync(files.Path(SourceName), Guid.NewGuid(), token);
        await using var copy = await SyncStore.OpenAsync(files.Path("copy"), Guid.NewGuid(), token);
        var history = new SyncChange[SyncPages.MaximumChanges];
        for (var index = 0; index < history.Length; index++)
        {
            history[index] = new(source.Replica, index + 1, index + 1, SharedKey, SampleValue, false);
        }

        _ = await source.ApplyAsync(history, token);
        await using var host = new Loopback(source.CreatePagedServer(Operation, Allow));
        await using var link = await host.ConnectAsync(token);
        await Assert.That((await link.ExecuteAsync(Operation, token)).Length).IsGreaterThan(SyncPages.MaximumChanges);
        var pull = copy.PullAsync(link.WatchQueryAsync(Operation, token), token);
        await WaitForCountAsync(copy, SyncPages.MaximumChanges, token);
        _ = await source.SetAsync(SharedKey, "more", token);
        await Assert.That(async () => await pull).Throws<InvalidOperationException>();
        await Assert.That(copy.Export().Length).IsEqualTo(SyncPages.MaximumChanges);
    }

    /// <summary>A client without the reactive capability is refused, whatever its first message is.</summary>
    /// <param name="operation">First request. The second one has the length of the capability request.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a")]
    [Arguments("reactivedb.subscribx")]
    public async Task SequentialClientsAreRefused(string operation)
    {
        using var files = new Files();
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        await using var source = await SyncStore.OpenAsync(files.Path(SourceName), Guid.NewGuid(), deadline.Token);
        await using var host = new Loopback(source.CreatePagedServer(Operation, Allow));
        await using var client = await host.ConnectAsync(false, deadline.Token);
        await Assert.That(async () => await client.ExecuteAsync(operation, deadline.Token)).Throws<IOException>();
        await Assert.That(async () => await host.FirstSession).Throws<InvalidDataException>();
        await Assert.That(host.Peer!.Handle).IsEqualTo(IntPtr.Zero);
    }

    /// <summary>Silent peers expire during setup. The timers cannot cancel an established subscription.</summary>
    /// <param name="authenticated">Whether to finish TLS before going silent.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SilentPeersExpireOnlyDuringSetup(bool authenticated)
    {
        using var files = new Files();
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        var token = deadline.Token;
        var clock = new DatabaseLinkCorrelationTests.DeadlineClock();
        await using var source = await SyncStore.OpenAsync(files.Path(SourceName), Guid.NewGuid(), clock, token);
        var server = source.CreatePagedServer(Operation, Allow);
        await using var host = new Loopback(server);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
        using var accepted = await listener.AcceptTcpClientAsync(token);
        var certificates = SharedLinkCertificates.Value;
        await using var idle = authenticated ? await host.ConnectAsync(false, token) : null;
        var session = authenticated
            ? host.FirstSession
            : server.ServeAsync(accepted.GetStream(), certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, token);
        await Assert.That(clock.TimerCount).IsEqualTo(1);
        const int seconds = 15;
        clock.Advance(TimeSpan.FromSeconds(seconds));
        await Assert.That(async () => await session.WaitAsync(token)).Throws<OperationCanceledException>();
        await Assert.That(token.IsCancellationRequested).IsFalse();

        await using var client = await host.ConnectAsync(token);
        await using var updates = client.WatchQueryAsync(Operation, token).GetAsyncEnumerator(token);
        await Assert.That(await updates.MoveNextAsync()).IsTrue();
        clock.Advance(TimeSpan.FromMinutes(1));
        _ = await source.SetAsync(SharedKey, SampleValue, token);
        await Assert.That(await updates.MoveNextAsync()).IsTrue();
    }

    /// <summary>The default overload checks revocation online, which these private certificates cannot pass.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultRevocationIsOnline()
    {
        using var files = new Files();
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        await using var source = await SyncStore.OpenAsync(files.Path(SourceName), Guid.NewGuid(), deadline.Token);
        var server = source.CreatePagedServer(Operation, Allow);
        await using var empty = new MemoryStream();
        await Assert.That(async () => await server.ServeAsync(empty, SharedLinkCertificates.Value.Server, [SharedLinkCertificates.Value.Root], deadline.Token)).Throws<IOException>();
    }

    /// <summary>Creates offline edits of the shared key and of own keys.</summary>
    /// <param name="store">Edited replica.</param>
    /// <param name="name">Prefix of its own keys.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Edit completion.</returns>
    private static async Task EditAsync(SyncStore store, string name, CancellationToken token)
    {
        const int ownKeys = 7;
        const int single = 40;
        var history = new SyncChange[Edits - single];
        for (var index = 0; index < Edits; index++)
        {
            var key = index % ownKeys == 0 ? $"{name}-{index}" : SharedKey;
            var value = index % (ownKeys + 1) == 0 ? null : $"{name}-{index}";
            if (index < history.Length)
            {
                history[index] = new(store.Replica, index + 1, index + 1, key, value, value is null);
                continue;
            }

            if (index == history.Length)
            {
                // One commit restores the long history. Separate commits of all edits only cost time.
                _ = await store.ApplyAsync(history, token);
            }

            _ = await store.SetAsync(key, value, token);
        }
    }

    /// <summary>Waits until a store holds a number of changes.</summary>
    /// <param name="store">Importing store.</param>
    /// <param name="count">Expected changes.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Wait completion.</returns>
    private static async Task WaitForCountAsync(SyncStore store, int count, CancellationToken token)
    {
        await using var updates = store.WatchAsync(false, token).GetAsyncEnumerator(token);
        while (store.Export().Length < count)
        {
            await Assert.That(await updates.MoveNextAsync()).IsTrue();
        }
    }

    /// <summary>Allows every request.</summary>
    /// <param name="identity">Client identity.</param>
    /// <param name="operation">Operation name.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>True.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<bool> Allow(string identity, string operation, CancellationToken token) => ValueTask.FromResult(true);

    /// <summary>Temporary store files.</summary>
    private sealed class Files : IDisposable
    {
        /// <summary>Owned directory.</summary>
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => _directory.Delete(true);

        /// <summary>Names a store.</summary>
        /// <param name="name">Short name.</param>
        /// <returns>File path.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal string Path(string name) => System.IO.Path.Combine(_directory.FullName, $"{name}.dbrx");
    }

    /// <summary>Serves a paged endpoint on loopback connections.</summary>
    /// <param name="endpoint">Served endpoint.</param>
    private sealed class Loopback(SyncLinkServer endpoint) : IAsyncDisposable
    {
        /// <summary>Server shutdown signal.</summary>
        private readonly CancellationTokenSource _shutdown = new();

        /// <summary>Owned sockets.</summary>
        private readonly List<TcpClient> _sockets = [];

        /// <summary>Served sessions.</summary>
        private readonly List<Task> _sessions = [];

        /// <summary>Gets the number of connections.</summary>
        internal int Connections => _sessions.Count;

        /// <summary>Gets the first served session.</summary>
        internal Task FirstSession => _sessions[0];

        /// <summary>Gets the exposed client certificate of a sequential session.</summary>
        internal X509Certificate? Peer { get; private set; }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            await _shutdown.CancelAsync();
            Disconnect();
            foreach (var session in _sessions)
            {
                // Each session ends with the failure of its closed transport.
                await Assert.That(async () => await session).Throws<Exception>();
            }

            _shutdown.Dispose();
        }

        /// <summary>Connects a reactive client.</summary>
        /// <param name="token">Handshake deadline.</param>
        /// <returns>Authenticated client.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal Task<DatabaseLinkClient> ConnectAsync(CancellationToken token) => ConnectAsync(true, token);

        /// <summary>Connects a client.</summary>
        /// <param name="reactive">Whether the client uses the reactive capability.</param>
        /// <param name="token">Handshake deadline.</param>
        /// <returns>Authenticated client.</returns>
        internal async Task<DatabaseLinkClient> ConnectAsync(bool reactive, CancellationToken token)
        {
            var certificates = SharedLinkCertificates.Value;
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var socket = new TcpClient();
            _sockets.Add(socket);
            await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
            var accepted = await listener.AcceptTcpClientAsync(token);
            _sockets.Add(accepted);
            if (reactive)
            {
                _sessions.Add(endpoint.ServeAsync(accepted.GetStream(), certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, _shutdown.Token));
                return await DatabaseLinkClient.ConnectReactiveAsync(socket.GetStream(), "localhost", certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, token);
            }

            return await ConnectSequentialAsync(accepted, socket, token);
        }

        /// <summary>Closes the current connections. Later ones remain possible.</summary>
        internal void Disconnect()
        {
            foreach (var socket in _sockets.ToArray())
            {
                socket.Dispose();
            }
        }

        /// <summary>Retains the exposed certificate so the test can check its lifetime.</summary>
        /// <param name="accepted">Server socket.</param>
        /// <param name="socket">Client socket.</param>
        /// <param name="token">Handshake deadline.</param>
        /// <returns>Sequential client.</returns>
        private async Task<DatabaseLinkClient> ConnectSequentialAsync(TcpClient accepted, TcpClient socket, CancellationToken token)
        {
            var certificates = SharedLinkCertificates.Value;
            var connection = DatabaseLinkTls.AcceptAsync(accepted.GetStream(), certificates.Server, [certificates.Root], X509RevocationMode.NoCheck, _shutdown.Token);
            var client = await DatabaseLinkClient.ConnectAsync(socket.GetStream(), "localhost", certificates.Client, [certificates.Root], X509RevocationMode.NoCheck, token);
            Peer = (await connection).RemoteCertificate;
            _sessions.Add(endpoint.ServeSessionAsync(connection, _shutdown.Token).Unwrap());
            return client;
        }
    }
}
