// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State.Charts;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Editing;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks when the tiles of a dashboard run.</summary>
public sealed class DashboardFeedTests
{
    /// <summary>Statements that create a small table.</summary>
    private const string Script = "CREATE TABLE t (n INTEGER); INSERT INTO t VALUES (1);";

    /// <summary>Query with one number.</summary>
    private const string CountSql = "SELECT count(*) FROM t";

    /// <summary>Tile with one number.</summary>
    private const string Number = "count";

    /// <summary>Tile with a wrong query.</summary>
    private const string Wrong = "wrong";

    /// <summary>Tile without an open source.</summary>
    private const string Closed = "closed";

    /// <summary>Looks at the schedule in which a tile without a change must not run.</summary>
    private const int QuietLooks = 7;

    /// <summary>Longest wait for a state.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>A tile updates after a commit, not without one, and never while the dashboard is hidden.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FollowsCommits()
    {
        await using var session = SourceFactory.CreateMemory(1);
        var reported = 0L;
        using var changes = session.Changes!.Subscribe(new ActionObserver(version => Volatile.Write(ref reported, version)));
        _ = await session.ExecuteAsync(Script, default);

        // The report of the last statement would run the tiles a second time when it comes after them.
        await Eventually.HoldsAsync(() => Volatile.Read(ref reported) == session.Snapshot.Version);
        var states = new BlockingCollection<TileState>();
        var looks = 0;
        await using var feed = new DashboardFeed(
            source =>
            {
                _ = Interlocked.Increment(ref looks);
                return source.Fits(session) ? session : null;
            },
            states.Add,
            TimeProvider.System);
        feed.Replace([Tile(session, Number, TileKind.Number, CountSql), Tile(session, "rows", TileKind.Table, "SELECT * FROM t"), Tile(session, Wrong, TileKind.Table, "SELECT * FROM missing")]);
        feed.Resume();
        await Assert.That(await NextAsync(states, Number)).IsEqualTo("1");
        await Assert.That(await NextAsync(states, "rows")).IsEqualTo("1 rows");
        await Assert.That(await NextAsync(states, Wrong)).Contains("missing");

        // The feed asks for the source of each of the three tiles whenever it looks at the schedule.
        var enough = Volatile.Read(ref looks) + (QuietLooks * (1 + 1 + 1));
        await Eventually.HoldsAsync(() => Volatile.Read(ref looks) >= enough);
        while (states.TryTake(out var extra))
        {
            // The tile with the problem may try again. The good ones must not run without a change.
            await Assert.That(extra.Id).IsEqualTo(Wrong);
        }

        _ = await session.ExecuteAsync("INSERT INTO t VALUES (2), (3);", default);
        await Assert.That(await NextAsync(states, Number)).IsEqualTo("3");
        await Assert.That(TileText.Trend(feed.State(Number).Result!)).IsEqualTo("Up 2 from 1");
        feed.Pause();
        await feed.Loop.WaitAsync(Patience);
        var last = Volatile.Read(ref looks);
        while (states.TryTake(out _))
        {
            // Earlier states are not part of the next check.
        }

        _ = await session.ExecuteAsync("INSERT INTO t VALUES (4);", default);
        await Assert.That(states.Count).IsEqualTo(0);
        await Assert.That(Volatile.Read(ref looks)).IsEqualTo(last);
        feed.Resume();
        await Assert.That(await NextAsync(states, Number)).IsEqualTo("4");
    }

    /// <summary>A tile never reads another database in memory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TellsDatabasesInMemoryApart()
    {
        await using var first = SourceFactory.CreateMemory(1);
        await using var second = SourceFactory.CreateMemory(1 + 1);
        await Assert.That(TileSource.Of(second).Fits(second)).IsTrue();
        await Assert.That(TileSource.Of(second).Fits(first)).IsFalse();
    }

    /// <summary>A database file stays the same source under another name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecognizesFiles()
    {
        using var folder = new TemporaryDirectory();
        await using var session = await SourceFactory.OpenDatabaseAsync(folder.File("t.dbrx"), true, default);
        await Assert.That((TileSource.Of(session) with { Name = "earlier" }).Fits(session)).IsTrue();
    }

    /// <summary>A number comes from the last row of a long result, and its trend from the rows before it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShowsTheLastRow()
    {
        const int rows = 2000;
        await using var session = SourceFactory.CreateMemory(1);
        var tile = Tile(session, Number, TileKind.Number, $"SELECT range + 1 AS day FROM range({rows}) ORDER BY 1");
        foreach (var snapshot in (DatabaseSnapshot?[])[session.Store.Current, null])
        {
            var result = await TileQuery.RunAsync(tile, session, snapshot, default);
            await Assert.That(result.Value).IsEqualTo(rows);
            await Assert.That(result.IsPart).IsFalse();
            await Assert.That(result.Trend.Count).IsEqualTo(TileQuery.TrendLength);
            await Assert.That(result.Trend[^1]).IsEqualTo(rows);
            await Assert.That((await TileQuery.RunAsync(tile with { Kind = TileKind.Table }, session, snapshot, default)).IsPart).IsTrue();
        }
    }

    /// <summary>A tile that is visible again shows the changes that were made while it was hidden.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CatchesUp()
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, default);
        var states = new BlockingCollection<TileState>();
        await using var feed = new DashboardFeed(_ => session, states.Add, TimeProvider.System);
        feed.Replace([Tile(session, Number, TileKind.Number, CountSql)]);
        feed.Resume();
        await Assert.That(await NextAsync(states, Number)).IsEqualTo("1");
        feed.Pause();
        await feed.Loop.WaitAsync(Patience);
        while (states.TryTake(out _))
        {
            // Earlier states are not part of the next check.
        }

        _ = await session.ExecuteAsync("INSERT INTO t VALUES (2);", default);
        feed.Resume();
        await Assert.That(await NextAsync(states, Number)).IsEqualTo("2");
    }

    /// <summary>A dashboard file cannot change data, and a closed source is reported.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesChanges()
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, default);
        var states = new BlockingCollection<TileState>();
        await using var feed = new DashboardFeed(source => source.Fits(session) ? session : null, states.Add, TimeProvider.System);
        var closed = new DashboardTile(Closed, "Closed", TileKind.Table, new("other", "SQLite", "/data/other.sqlite"), "SELECT 1");
        feed.Replace([Tile(session, "drop", TileKind.Table, "DROP TABLE t"), Tile(session, "two", TileKind.Table, "SELECT 1; SELECT 2"), closed]);
        feed.Resume();
        await Assert.That(await NextAsync(states, "drop")).IsEqualTo("A tile can only read data.");
        await Assert.That(await NextAsync(states, "two")).IsEqualTo("Use one query for each tile.");
        await Assert.That(await NextAsync(states, Closed)).IsEqualTo(Closed);
        await Assert.That((await session.ExecuteAsync(CountSql, default)).Statements).IsEqualTo(1);
    }

    /// <summary>A source without change reports runs again after its time.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatsOtherSources()
    {
        using var folder = new TemporaryDirectory();
        await using var session = await SourceFactory.OpenSqliteAsync(folder.File("a.sqlite"), true, default);
        _ = await session.ExecuteAsync(Script, default);
        var states = new BlockingCollection<TileState>();
        var time = new Data.Editing.ManualTime();
        await using var feed = new DashboardFeed(_ => session, states.Add, time);
        feed.Replace([Tile(session, Number, TileKind.Number, CountSql) with { Seconds = DashboardTile.FewestSeconds }]);
        feed.Resume();
        await Assert.That(await NextAsync(states, Number)).IsEqualTo("1");
        _ = await session.ExecuteAsync("INSERT INTO t VALUES (2);", default);
        await Assert.That(states.Count).IsEqualTo(0);
        time.Advance(1);
        await Assert.That(await NextAsync(states, Number)).IsEqualTo("2");
    }

    /// <summary>A source that closes just before a refresh leaves a message in its tiles, and the dashboard goes on.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SurvivesAClosedSource()
    {
        await using var second = SourceFactory.CreateMemory(1);
        _ = await second.ExecuteAsync(Script, default);
        var first = SourceFactory.CreateMemory(1);
        _ = await first.ExecuteAsync(Script, default);
        IDataSession current = first;
        var states = new BlockingCollection<TileState>();
        await using var feed = new DashboardFeed(_ => Volatile.Read(ref current), states.Add, TimeProvider.System);
        feed.Replace([Tile(second, Number, TileKind.Number, CountSql)]);
        await first.DisposeAsync();
        feed.Resume();
        await Assert.That(await NextAsync(states, Number)).IsNotEqualTo("1");
        Volatile.Write(ref current, second);
        await Assert.That(await NextAsync(states, Number)).IsEqualTo("1");
        await Assert.That(feed.IsRunning).IsTrue();
    }

    /// <summary>The answer to an earlier query does not appear in a tile that was changed during the run.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ForgetsTheAnswerToEarlierSettings()
    {
        const string earlier = "SELECT 1";
        const string later = "SELECT 2";
        var answers = new HeldAnswers();
        await using var session = new ScriptSession(answers.Answer);
        var states = new BlockingCollection<TileState>();
        await using var feed = new DashboardFeed(_ => session, states.Add, TimeProvider.System);
        var tile = Tile(session, Number, TileKind.Number, earlier);
        answers.Hold();
        feed.Replace([tile]);
        feed.Resume();
        using var limit = new CancellationTokenSource(Patience);
        await Assert.That((await Task.Run(() => states.Take(limit.Token))).IsBusy).IsTrue();
        feed.Replace([tile with { Sql = later }]);
        answers.Release();
        await Assert.That(await NextAsync(states, Number)).IsEqualTo(string.Empty);
        await Assert.That(await NextAsync(states, Number)).IsEqualTo(later);
    }

    /// <summary>The rows stay visible when only the time between two runs changes, and go when the query changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsTheRowsOfTheSameQuery()
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, default);
        var states = new BlockingCollection<TileState>();
        await using var feed = new DashboardFeed(_ => session, states.Add, TimeProvider.System);
        var tile = Tile(session, Number, TileKind.Number, CountSql);
        feed.Replace([tile]);
        feed.Resume();
        await Assert.That(await NextAsync(states, Number)).IsEqualTo("1");
        feed.Pause();
        tile = tile with { Seconds = tile.Seconds + DashboardTile.FewestSeconds };
        feed.Replace([tile]);
        await Assert.That(feed.State(Number).Result?.Number).IsEqualTo("1");
        feed.Replace([tile with { Sql = "SELECT 2" }]);
        await Assert.That(feed.State(Number).Result).IsNull();
    }

    /// <summary>Creates a tile.</summary>
    /// <param name="session">Source.</param>
    /// <param name="id">Identity.</param>
    /// <param name="kind">Kind.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The tile.</returns>
    private static DashboardTile Tile(IDataSession session, string id, TileKind kind, string sql) => new(id, id, kind, TileSource.Of(session), sql);

    /// <summary>Waits for the next finished run of a tile.</summary>
    /// <param name="states">Reported states.</param>
    /// <param name="id">Tile.</param>
    /// <returns>Its number, rows or problem.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string> NextAsync(BlockingCollection<TileState> states, string id) => Task.Run(() =>
    {
        using var limit = new CancellationTokenSource(Patience);
        while (true)
        {
            var state = states.Take(limit.Token);
            if (state.Id == id && !state.IsBusy)
            {
                return state switch
                {
                    { IsMissing: true } => Closed,
                    { Error: { } error } => error,
                    { Result: null } => string.Empty,
                    _ => state.Result!.Number ?? $"{state.Result.Rows.Length} rows",
                };
            }
        }
    });
}
