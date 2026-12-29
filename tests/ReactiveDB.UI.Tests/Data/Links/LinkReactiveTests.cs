// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Channels;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks pushed query results through the desktop authenticated link adapter.</summary>
public sealed class LinkReactiveTests
{
    /// <summary>Name shared by the snapshot test queries.</summary>
    private const string OperationName = "items.list";

    /// <summary>Observed query without an order.</summary>
    private const string ItemsSql = "SELECT id FROM items";

    /// <summary>Observed query with an order.</summary>
    private const string OrderedSql = "SELECT id FROM items ORDER BY id";

    /// <summary>Command that adds a row.</summary>
    private const string AddName = "items.add";

    /// <summary>Title of the only tile.</summary>
    private const string TileTitle = "Items";

    /// <summary>Creates the initial one-row database.</summary>
    private const string InitialScript = "CREATE TABLE items (id INTEGER); INSERT INTO items VALUES (1);";

    /// <summary>Commits the second row.</summary>
    private const string InsertSecond = "INSERT INTO items VALUES (2)";

    /// <summary>Number of rows after the second commit.</summary>
    private const int UpdatedRows = 2;

    /// <summary>Longest wait for a network update.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>A query receives its initial result and a committed change without another request.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReceivesCommittedSnapshots()
    {
        var operation = new SharedOperation(OperationName, OrderedSql, false);
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operation);
        var (_, identity) = fixture.Invite("Live client");
        fixture.Update(operation);
        await using var session = await fixture.ConnectAsync(identity);
        await Assert.That(session.SupportsLiveQueries).IsTrue();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        await using var cursor = session.WatchQueryAsync(operation.Name, timeout.Token).GetAsyncEnumerator(timeout.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current.Rows.Length).IsEqualTo(1);
        var version = cursor.Current.Version;
        _ = await fixture.Database.ExecuteAsync(InsertSecond, timeout.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current.Rows.Length).IsEqualTo(UpdatedRows);
        await Assert.That(cursor.Current.Version).IsGreaterThan(version);
        var names = new List<string>();
        await foreach (var item in session.BrowseAsync(null, timeout.Token))
        {
            names.Add(item.Name);
        }

        await Assert.That(string.Join(",", names)).IsEqualTo(operation.Name);
    }

    /// <summary>A query of an attached database is offered without live results. A client that watches it anyway is refused, and the owner sees why.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesToWatchAttachedDatabases()
    {
        SharedOperation[] operations = [new(OperationName, "SELECT id FROM other.items", false), new("items.own", ItemsSql, false)];
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operations);
        var (_, identity) = fixture.Invite("Client");
        fixture.Update(operations);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        _ = await ((NativeSession)fixture.Database).AttachAsync("other", ":memory:", false, timeout.Token);
        _ = await fixture.Database.ExecuteAsync("CREATE TABLE other.items (id INTEGER); INSERT INTO other.items VALUES (7)", timeout.Token);
        await using var session = await fixture.ConnectAsync(identity);
        await Assert.That(session.CanWatch(OperationName)).IsFalse();
        await Assert.That(session.CanWatch("items.own")).IsTrue();
        await Assert.That(await SessionReader.TextAsync(session, OperationName)).IsEqualTo("7");
        await using var watch = session.WatchQueryAsync(OperationName, timeout.Token).GetAsyncEnumerator(timeout.Token);
        await Assert.That(async () => await watch.MoveNextAsync()).Throws<InvalidOperationException>();
        _ = await fixture.RequestsAsync($"Client|{OperationName}||Failed: A live query can read only the shared database itself, but this one reads the attached database 'other'.");
    }

    /// <summary>Only published, observable query names can run in a dashboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsCommandsAndUnknownNamesInTiles()
    {
        var query = new SharedOperation(OperationName, ItemsSql, false);
        var command = new SharedOperation("items.clear", "DELETE FROM items", true);
        await using var fixture = await LinkFixture.StartAsync(InitialScript, query, command);
        var (_, identity) = fixture.Invite("Tile reader");
        fixture.Update(query, command);
        await using var session = await fixture.ConnectAsync(identity);
        await Assert.That(TileQuery.Problem(session, query.Name)).IsNull();
        await Assert.That(TileQuery.Problem(session, command.Name)).IsNotNull();
        await Assert.That(TileQuery.Problem(session, "SELECT 1")).IsNotNull();
        var tile = new DashboardTile("preview", "Preview", TileKind.Table, TileSource.Of(session), query.Name);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That((await TileQuery.RunAsync(tile, session, null, timeout.Token)).Rows.Length).IsEqualTo(1);
    }

    /// <summary>Dashboard rows update from the pushed stream even when the refresh period is a day.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UpdatesDashboardDirectlyFromSnapshots()
    {
        var operation = new SharedOperation(OperationName, OrderedSql, false);
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operation);
        var (_, identity) = fixture.Invite("Dashboard client");
        fixture.Update(operation);
        await using var session = await fixture.ConnectAsync(identity);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var updates = Channel.CreateUnbounded<TileState>();
        await using var feed = new DashboardFeed(_ => session, state => updates.Writer.TryWrite(state), TimeProvider.System);
        feed.Replace([new("tile", TileTitle, TileKind.Table, TileSource.Of(session), operation.Name, Seconds: DashboardTile.MostSeconds)]);
        feed.Resume();
        var initial = await NextResultAsync();
        await Assert.That(initial.Result!.Rows.Length).IsEqualTo(1);
        _ = await fixture.Database.ExecuteAsync(InsertSecond, timeout.Token);
        var changed = await NextResultAsync();
        await Assert.That(changed.Result!.Rows.Length).IsEqualTo(UpdatedRows);

        async Task<TileState> NextResultAsync()
        {
            while (true)
            {
                var state = await updates.Reader.ReadAsync(timeout.Token);
                if (state.Result is not null)
                {
                    return state;
                }

                await Assert.That(state.Error).IsNull();
            }
        }
    }

    /// <summary>Stopping one cursor leaves another subscribed query active.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelsOnlyTheRequestedQuery()
    {
        var operation = new SharedOperation(OperationName, ItemsSql, false);
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operation);
        var (_, identity) = fixture.Invite("Two queries");
        fixture.Update(operation);
        await using var session = await fixture.ConnectAsync(identity);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var first = session.WatchQueryAsync(operation.Name, timeout.Token).GetAsyncEnumerator(timeout.Token);
        await using var second = session.WatchQueryAsync(operation.Name, timeout.Token).GetAsyncEnumerator(timeout.Token);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await first.DisposeAsync();
        _ = await fixture.Database.ExecuteAsync(InsertSecond, timeout.Token);
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(second.Current.Rows.Length).IsEqualTo(UpdatedRows);
    }

    /// <summary>Withdrawing one client ends its observation and leaves the one of another client running.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RevokesOnlyOneClient()
    {
        var operation = new SharedOperation(OperationName, ItemsSql, false);
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operation);
        var (withdrawn, first) = fixture.Invite("Withdrawn client");
        var (_, second) = fixture.Invite("Remaining client");
        fixture.Update(operation);
        await using var refused = await fixture.ConnectAsync(first);
        await using var allowed = await fixture.ConnectAsync(second);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        await using var ended = refused.WatchQueryAsync(operation.Name, timeout.Token).GetAsyncEnumerator(timeout.Token);
        await using var kept = allowed.WatchQueryAsync(operation.Name, timeout.Token).GetAsyncEnumerator(timeout.Token);
        await Assert.That(await ended.MoveNextAsync()).IsTrue();
        await Assert.That(await kept.MoveNextAsync()).IsTrue();
        fixture.Revoke(withdrawn, operation);
        await Assert.That(async () => await ended.MoveNextAsync()).Throws<AuthenticationException>();
        _ = await fixture.Database.ExecuteAsync(InsertSecond, timeout.Token);
        do
        {
            await Assert.That(await kept.MoveNextAsync()).IsTrue();
        }
        while (kept.Current.Rows.Length != UpdatedRows);
    }

    /// <summary>The owner sees multiplexed requests in the same way as ordinary ones.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecordsMultiplexedRequests()
    {
        const string hidden = "items.hidden";
        const string broken = "items.broken";
        SharedOperation[] operations =
        [
            new(OperationName, ItemsSql, false) { Rows = 1 },
            new(AddName, InsertSecond, true),
            new(hidden, "SELECT 1", false),
            new(broken, "SELECT * FROM missing", false),
        ];
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operations);
        var (_, identity) = fixture.Invite("Client", [OperationName, AddName, broken]);
        fixture.Update(operations);
        using var owned = identity;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var socket = new TcpClient();
        await socket.ConnectAsync(IPAddress.Loopback, fixture.Host.Port, timeout.Token);
        await using var client = await DatabaseLinkClient.ConnectReactiveAsync(
            socket.GetStream(),
            LinkAddresses.Localhost,
            identity.Certificate,
            identity.Authorities,
            X509RevocationMode.NoCheck,
            timeout.Token);
        await Assert.That((await client.ExecuteAsync(LinkProtocol.ListOperation, timeout.Token)).Length > 0).IsTrue();
        await Assert.That(Encoding.UTF8.GetString(await client.ExecuteAsync(AddName, timeout.Token))).IsEqualTo("1");
        _ = await client.ExecuteAsync(OperationName, timeout.Token);
        await Assert.That(async () => await client.ExecuteAsync(hidden, timeout.Token)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await client.ExecuteAsync("items.unknown", timeout.Token)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await client.ExecuteAsync(broken, timeout.Token)).Throws<InvalidOperationException>();
        foreach (var name in (string[])[AddName, hidden, LinkProtocol.ListOperation])
        {
            await using var watch = client.WatchQueryAsync(name, timeout.Token).GetAsyncEnumerator(timeout.Token);
            await Assert.That(async () => await watch.MoveNextAsync()).Throws<UnauthorizedAccessException>();
        }

        _ = await fixture.RequestsAsync(
            "Client|reactivedb.operations|3|OK",
            $"Client|{AddName}|1|OK",
            "Client|items.list|1|First 1 row, the limit of this operation",
            "Client|items.hidden||Denied: not allowed for this client",
            "Client|items.unknown||Denied: not shared",
            "Client|items.broken||Failed: ",
            $"Client|{AddName}||Denied: not allowed for this client");
    }

    /// <summary>Changed rules never share the evaluations of earlier ones.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacesRulesTogetherWithTheirObservations()
    {
        await using var fixture = await LinkFixture.StartAsync(InitialScript);
        using var context = new LinkHostContext(
            fixture.Database,
            LinkIssuer.CreateAuthority("Rules", TimeProvider.System.GetUtcNow()),
            [],
            fixture.Activity,
            new(1));
        var earlier = context.Grants;
        var rules = new LinkRules([], []);
        context.Rules = rules;
        await Assert.That(ReferenceEquals(context.Grants.Rules, rules)).IsTrue();
        await Assert.That(ReferenceEquals(context.Rules, rules)).IsTrue();
        await Assert.That(ReferenceEquals(context.Grants.Subscriptions, earlier.Subscriptions)).IsFalse();
    }

    /// <summary>A tile says that its connection is lost, keeps its rows, and shows new ones after the owner shares again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MarksRowsOfLostConnection()
    {
        var operation = new SharedOperation(OperationName, OrderedSql, false);
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operation);
        var (_, identity) = fixture.Invite("Interrupted dashboard");
        fixture.Update(operation);
        await using var session = await fixture.ConnectAsync(identity);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var updates = Channel.CreateUnbounded<TileState>();
        await using var feed = new DashboardFeed(_ => session, state => updates.Writer.TryWrite(state), TimeProvider.System);
        feed.Replace([new("tile", TileTitle, TileKind.Table, TileSource.Of(session), operation.Name)]);
        feed.Resume();
        _ = await NextAsync(updates.Reader, static state => state.Result is not null, timeout.Token);
        var port = fixture.Host.Port;
        await fixture.Host.DisposeAsync();
        var interrupted = await NextAsync(updates.Reader, static state => state.Error is not null, timeout.Token);
        await Assert.That(interrupted.Error).Contains("connection was lost");
        await Assert.That(interrupted.Result!.Rows.Length).IsEqualTo(1);
        _ = await fixture.Database.ExecuteAsync(InsertSecond, timeout.Token);
        fixture.Start(port, operation);
        var restored = await NextAsync(updates.Reader, static state => state.Error is null && state.Result!.Rows.Length == UpdatedRows, timeout.Token);
        await Assert.That(restored.IsMissing).IsFalse();
    }

    /// <summary>A tile whose shared query has become a command shows a problem. The new subscription never runs the command.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NeverRunsACommandForATile()
    {
        var operation = new SharedOperation(OperationName, ItemsSql, false);
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operation);
        var (_, identity) = fixture.Invite("Tile owner");
        fixture.Update(operation);
        await using var session = await fixture.ConnectAsync(identity);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var updates = Channel.CreateUnbounded<TileState>();
        await using var feed = new DashboardFeed(_ => session, state => updates.Writer.TryWrite(state), TimeProvider.System);
        feed.Replace([new("tile", TileTitle, TileKind.Table, TileSource.Of(session), operation.Name)]);
        feed.Resume();
        _ = await NextAsync(updates.Reader, static state => state.Result is not null, timeout.Token);
        fixture.Update(operation with { Sql = InsertSecond, IsCommand = true });
        _ = await NextAsync(updates.Reader, static state => state is { IsBusy: false, Error: not null }, timeout.Token);
        await Assert.That(await SessionReader.TextAsync(fixture.Database, "SELECT count(*) FROM items")).IsEqualTo("1");
    }

    /// <summary>A tile whose shared query failed asks again after a while without a click.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetriesFailedTile()
    {
        var operation = new SharedOperation(OperationName, "SELECT id FROM later", false);
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operation);
        var (_, identity) = fixture.Invite("Early dashboard");
        fixture.Update(operation);
        await using var session = await fixture.ConnectAsync(identity);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var updates = Channel.CreateUnbounded<TileState>();
        var time = new ShiftedTime();
        await using var feed = new DashboardFeed(_ => session, state => updates.Writer.TryWrite(state), time);
        feed.Replace([new("tile", TileTitle, TileKind.Table, TileSource.Of(session), operation.Name)]);
        feed.Resume();
        _ = await NextAsync(updates.Reader, static state => state.Error is not null, timeout.Token);
        _ = await fixture.Database.ExecuteAsync("CREATE TABLE later(id INTEGER); INSERT INTO later VALUES (1)", timeout.Token);
        time.Advance(TimeSpan.FromMinutes(1));
        var recovered = await NextAsync(updates.Reader, static state => state.Result is not null, timeout.Token);
        await Assert.That(recovered.Error).IsNull();
    }

    /// <summary>A tile tells that its shared query ended, and asks again after a while.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetriesEndedTile()
    {
        var operation = new SharedOperation(OperationName, OrderedSql, false);
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operation);
        var (_, identity) = fixture.Invite("Ended dashboard");
        fixture.Update(operation);
        await using var session = await fixture.ConnectAsync(identity);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var updates = Channel.CreateUnbounded<TileState>();
        var time = new ShiftedTime();
        await using var feed = new DashboardFeed(_ => session, state => updates.Writer.TryWrite(state), time);
        feed.Replace([new("tile", TileTitle, TileKind.Table, TileSource.Of(session), operation.Name)]);
        feed.Resume();
        _ = await NextAsync(updates.Reader, static state => state.Result is not null, timeout.Token);
        await fixture.Database.DisposeAsync();
        var ended = await NextAsync(updates.Reader, static state => state.Error is not null, timeout.Token);
        await Assert.That(ended.Error).IsEqualTo("The shared query ended. It starts again shortly.");
        await Assert.That(ended.Result!.Rows.Length).IsEqualTo(1);
        time.Advance(TimeSpan.FromMinutes(1));
        _ = await NextAsync(updates.Reader, static state => state.IsBusy, timeout.Token);
    }

    /// <summary>Tiles of a hidden dashboard, of a changed query and with a wrong name end or explain their observation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FollowsChangedTile()
    {
        const string other = "items.count";
        SharedOperation[] operations = [new(OperationName, OrderedSql, false), new(other, "SELECT 7 AS n", false), new(AddName, InsertSecond, true)];
        await using var fixture = await LinkFixture.StartAsync(InitialScript, operations);
        var (_, identity) = fixture.Invite("Changing dashboard");
        fixture.Update(operations);
        await using var session = await fixture.ConnectAsync(identity);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var updates = Channel.CreateUnbounded<TileState>();
        await using var feed = new DashboardFeed(_ => session, state => updates.Writer.TryWrite(state), TimeProvider.System);
        var tile = new DashboardTile("tile", TileTitle, TileKind.Table, TileSource.Of(session), OperationName);
        feed.Replace([tile]);
        feed.Resume();
        _ = await NextAsync(updates.Reader, static state => state.Result is not null, timeout.Token);
        feed.Replace([tile with { Sql = other, Kind = TileKind.Number }]);
        var changed = await NextAsync(updates.Reader, static state => state.Result?.Number is not null, timeout.Token);
        await Assert.That(changed.Result!.Number).IsEqualTo("7");
        feed.Replace([tile with { Sql = AddName }]);
        var refused = await NextAsync(updates.Reader, static state => state.Error is not null, timeout.Token);
        await Assert.That(refused.Error).IsEqualTo("Choose a shared query that supports live results.");
        feed.Refresh("tile");
        _ = await NextAsync(updates.Reader, static state => state.Error is not null, timeout.Token);
        feed.Pause();
        await feed.Loop.WaitAsync(timeout.Token);
        await Assert.That((await fixture.Database.ExecuteAsync(ItemsSql, timeout.Token)).Statements).IsEqualTo(1);
    }

    /// <summary>Waits for a state of the only tile.</summary>
    /// <param name="states">Reported states.</param>
    /// <param name="isExpected">Recognizes the state.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>The first expected state.</returns>
    private static async Task<TileState> NextAsync(ChannelReader<TileState> states, Predicate<TileState> isExpected, CancellationToken cancellationToken)
    {
        while (true)
        {
            var state = await states.ReadAsync(cancellationToken);
            if (isExpected(state))
            {
                return state;
            }
        }
    }

    /// <summary>System clock that a test can move forward.</summary>
    private sealed class ShiftedTime : TimeProvider
    {
        /// <summary>Added ticks.</summary>
        private long _shift;

        /// <inheritdoc/>
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow().AddTicks(Interlocked.Read(ref _shift));

        /// <summary>Moves the clock forward.</summary>
        /// <param name="time">Added time.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Advance(TimeSpan time) => Interlocked.Add(ref _shift, time.Ticks);
    }
}
