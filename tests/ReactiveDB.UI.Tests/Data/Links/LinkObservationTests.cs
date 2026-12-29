// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Threading.Channels;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks the desktop server's native commit-backed observations.</summary>
public sealed class LinkObservationTests
{
    /// <summary>Longest allowed wait for a pushed result.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Name of the observed query.</summary>
    private const string OperationName = "items";

    /// <summary>Creates the observed table.</summary>
    private const string CreateItems = "CREATE TABLE items(id INTEGER)";

    /// <summary>Counts the committed rows.</summary>
    private const string CountItems = "SELECT count(*) AS n FROM items";

    /// <summary>Name of the attached database.</summary>
    private const string Attached = "other";

    /// <summary>Path of a database in memory.</summary>
    private const string InMemory = ":memory:";

    /// <summary>One commit that adds one row.</summary>
    private const string Insert = "INSERT INTO items VALUES (1)";

    /// <summary>Both native storage modes publish an initial snapshot and subsequent committed rows.</summary>
    /// <param name="file">Whether the native database is persisted to a file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PublishesCommittedRows(bool file)
    {
        var path = Path.Combine(Path.GetTempPath(), $"reactivedb-link-{Guid.NewGuid():N}.dbrx");
        try
        {
            await using var session = file
                ? await SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None)
                : SourceFactory.CreateMemory(1);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
            _ = await session.ExecuteAsync("CREATE TABLE items(id INTEGER); INSERT INTO items VALUES (1)", limit.Token);
            var operation = new SharedOperation(OperationName, "SELECT id FROM items ORDER BY id", false);
            await using var updates = LinkObservation.WatchAsync(session, token => LinkRunner.ObserveAsync((NativeSession)session, operation, token), limit.Token).GetAsyncEnumerator(limit.Token);
            await Assert.That(await updates.MoveNextAsync()).IsTrue();
            await Assert.That(Encoding.UTF8.GetString(updates.Current.Rows.Span)).IsEqualTo("[{\"id\":1}]");
            await Assert.That(updates.Current.Version).IsEqualTo(((NativeSession)session).Snapshot.Version);
            _ = await session.ExecuteAsync("INSERT INTO items VALUES (2)", limit.Token);
            do
            {
                await Assert.That(await updates.MoveNextAsync()).IsTrue();
            }
            while (!Encoding.UTF8.GetString(updates.Current.Rows.Span).Contains("2", StringComparison.Ordinal));
            await Assert.That(Encoding.UTF8.GetString(updates.Current.Rows.Span)).IsEqualTo("[{\"id\":1},{\"id\":2}]");
            await Assert.That(updates.Current.Version > 0).IsTrue();
            await Assert.That(updates.Current.Version).IsEqualTo(((NativeSession)session).Snapshot.Version);
        }
        finally
        {
            if (file && File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>A database that changes during every evaluation publishes at once, and its rows and version come from the same snapshot.</summary>
    /// <param name="isBefore">Whether the commit comes between the start of the evaluation and its query, or behind the query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PublishesWhileCommitsNeverStop(bool isBefore)
    {
        const int publications = 5;
        await using var session = SourceFactory.CreateMemory(1);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        _ = await session.ExecuteAsync(CreateItems, limit.Token);
        var start = session.Snapshot.Version;
        var operation = new SharedOperation(OperationName, CountItems, false);
        var runs = 0;
        await using var updates = LinkObservation.WatchAsync(
            session,
            async token =>
            {
                runs++;
                if (isBefore)
                {
                    _ = await session.ExecuteAsync(Insert, token);
                }

                var answer = await LinkRunner.ObserveAsync(session, operation, token);
                if (!isBefore)
                {
                    _ = await session.ExecuteAsync(Insert, token);
                }

                return answer;
            },
            limit.Token).GetAsyncEnumerator(limit.Token);
        for (var publication = 1; publication <= publications; publication++)
        {
            await Assert.That(await updates.MoveNextAsync()).IsTrue();
            await Assert.That(runs).IsEqualTo(publication);
            await Assert.That(updates.Current.Version - start).IsEqualTo(isBefore ? publication : publication - 1);
            await Assert.That(Encoding.UTF8.GetString(updates.Current.Rows.Span)).IsEqualTo($"[{{\"n\":{updates.Current.Version - start}}}]");
        }
    }

    /// <summary>A query names the version that its rows come from, although another commit always comes between its start and its first row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamesTheVersionBesideAWriter()
    {
        const int commits = 5;
        await using var session = SourceFactory.CreateMemory(1);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        _ = await session.ExecuteAsync(CreateItems, limit.Token);
        var start = session.Snapshot.Version;
        var (started, committed) = (Channel.CreateUnbounded<int>(), Channel.CreateUnbounded<int>());
        var writing = Task.Run(
            async () =>
            {
                await foreach (var commit in started.Reader.ReadAllAsync(limit.Token))
                {
                    _ = await session.ExecuteAsync(Insert, limit.Token);
                    _ = committed.Writer.TryWrite(commit);
                }
            },
            limit.Token);
        for (var commit = 0; commit < commits; commit++)
        {
            var (result, version) = NativeRunner.ReadCommitted(session.Store, CountItems, 1, limit.Token);
            _ = started.Writer.TryWrite(commit);
            await Assert.That(await committed.Reader.ReadAsync(limit.Token)).IsEqualTo(commit);
            await Assert.That(session.Snapshot.Version).IsEqualTo(version + 1);
            await Assert.That(await SessionReader.TextAsync(result.Rows!.Rows)).IsEqualTo($"{version - start}");
            await Assert.That(version - start).IsEqualTo(commit);
        }

        started.Writer.Complete();
        await writing;
    }

    /// <summary>A query that reads an attached database cannot be live, because the version of the shared database says nothing about its rows. Clients can still ask for them.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT count(*) AS n FROM other.items")]
    [Arguments("SELECT count(*) AS n FROM other.main.items")]
    [Arguments("SELECT count(*) AS n FROM Other . items")]
    [Arguments("SELECT count(*) AS n FROM \"other\".items")]
    [Arguments("SELECT (SELECT count(*) FROM other.items) AS n FROM items")]
    [Arguments("SELECT count(*) AS other FROM items CROSS JOIN other.items AS o")]
    [Arguments("SELECT count(*) AS n FROM query_table('other.items')")]
    [Arguments("SELECT count(*) AS n FROM query_table(['other.items'])")]
    [Arguments("SELECT n FROM (SELECT count(*) AS n FROM other.items) AS inside")]
    public async Task RefusesAttachedDatabases(string sql)
    {
        await using var session = SourceFactory.CreateMemory(1);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        _ = await session.ExecuteAsync($"{CreateItems}; {Insert}", limit.Token);
        _ = await session.AttachAsync(Attached, InMemory, false, limit.Token);
        _ = await session.ExecuteAsync("CREATE TABLE other.items(id INTEGER); INSERT INTO other.items VALUES (1)", limit.Token);
        var operation = new SharedOperation(OperationName, sql, false);
        await Assert.That(async () => await LinkRunner.ObserveAsync(session, operation, limit.Token)).Throws<NotSupportedException>().WithMessageContaining("reads the attached database '");
        await Assert.That(Encoding.UTF8.GetString((await LinkRunner.RunAsync(session, operation, limit.Token)).Data.Span)).Contains(":1}");
        var own = new SharedOperation("own", CountItems, false);
        var list = Encoding.UTF8.GetString((await LinkRunner.ListAsync([operation, own], session)).Data.Span);
        await Assert.That(LinkResponse.Operations(Encoding.UTF8.GetBytes(list))[0].SupportsSnapshots).IsFalse();
        await Assert.That(LinkResponse.Operations(Encoding.UTF8.GetBytes(list))[1].SupportsSnapshots).IsTrue();
    }

    /// <summary>Queries of the shared database stay live while others are attached, also with its own name, and with a table or alias that has the name of the other one.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(CountItems)]
    [Arguments("SELECT count(*) AS n FROM reactivedb.main.items")]
    [Arguments("SELECT count(*) AS n FROM reactivedb.side.more")]
    [Arguments("SELECT count(other.id) AS n FROM other")]
    [Arguments("SELECT count(*) AS n FROM items WHERE id <> length('other.items')")]
    [Arguments("SELECT count(*) AS n FROM query_table('main.items')")]
    [Arguments("SELECT count(other.id) AS n FROM items AS other;")]
    public async Task ObservesTheSharedDatabaseBesideAttachedOnes(string sql)
    {
        await using var session = SourceFactory.CreateMemory(1);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        _ = await session.ExecuteAsync($"{CreateItems}; {Insert}; CREATE TABLE other(id INTEGER); INSERT INTO other VALUES (1)", limit.Token);
        _ = await session.ExecuteAsync("CREATE SCHEMA side; CREATE TABLE side.more(id INTEGER); INSERT INTO side.more VALUES (1)", limit.Token);
        _ = await session.AttachAsync(Attached, InMemory, false, limit.Token);
        var update = await LinkRunner.ObserveAsync(session, new(OperationName, sql, false), limit.Token);
        await Assert.That(Encoding.UTF8.GetString(update.Rows.Span)).IsEqualTo("[{\"n\":1}]");
        await Assert.That(update.Version).IsEqualTo(session.Snapshot.Version);
    }

    /// <summary>Only one statement that returns rows can be observed.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Insert)]
    [Arguments($"{CountItems}; {CountItems}")]
    public async Task RefusesOtherStatements(string sql)
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(CreateItems, CancellationToken.None);
        await Assert.That(async () => await LinkRunner.ObserveAsync(session, new(OperationName, sql, false), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await SessionReader.TextAsync(session, CountItems)).IsEqualTo("0");
    }

    /// <summary>A commit that is reported after its rows were read does not publish them twice, and either token ends the observation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsRowsThatWerePublished()
    {
        const int evaluations = 2;
        await using var session = SourceFactory.CreateMemory(1);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var enumeration = new CancellationTokenSource();
        _ = await session.ExecuteAsync(CreateItems, limit.Token);
        var operation = new SharedOperation(OperationName, CountItems, false);
        var repeated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;
        await using var updates = LinkObservation.WatchAsync(
            session,
            async token =>
            {
                runs++;
                if (runs == 1)
                {
                    _ = await session.ExecuteAsync(Insert, token);
                }

                var answer = await LinkRunner.ObserveAsync(session, operation, token);
                if (runs == evaluations)
                {
                    _ = repeated.TrySetResult();
                }

                return answer;
            },
            limit.Token).GetAsyncEnumerator(enumeration.Token);
        await Assert.That(await updates.MoveNextAsync()).IsTrue();
        await Assert.That(Encoding.UTF8.GetString(updates.Current.Rows.Span)).IsEqualTo("[{\"n\":1}]");
        var next = updates.MoveNextAsync().AsTask();
        await repeated.Task.WaitAsync(limit.Token);
        await enumeration.CancelAsync();
        await Assert.That(async () => await next).Throws<OperationCanceledException>();
    }

    /// <summary>Only native databases have versions, and the end of their reports ends the observation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EndsWithTheReports()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var directory = new TemporaryDirectory();
        await using var other = await SourceFactory.OpenSqliteAsync(directory.File("a.sqlite"), true, limit.Token);
        await using var refused = LinkObservation.WatchAsync(other, static _ => throw new NotSupportedException(), limit.Token).GetAsyncEnumerator(limit.Token);
        await Assert.That(async () => await refused.MoveNextAsync()).Throws<NotSupportedException>();
        var completed = Channel.CreateUnbounded<long>();
        new LinkObservation.ChangeObserver(completed.Writer).OnCompleted();
        await completed.Reader.Completion.WaitAsync(limit.Token);
        var failed = Channel.CreateUnbounded<long>();
        new LinkObservation.ChangeObserver(failed.Writer).OnError(new IOException("Lost."));
        await Assert.That(async () => await failed.Reader.Completion).Throws<IOException>();
    }
}
