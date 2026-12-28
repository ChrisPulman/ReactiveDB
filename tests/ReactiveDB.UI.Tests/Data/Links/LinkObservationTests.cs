// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Threading.Channels;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks the desktop server's native commit-backed observations.</summary>
public sealed class LinkObservationTests
{
    /// <summary>Longest allowed wait for a pushed result.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Name of the observed query.</summary>
    private const string OperationName = "items";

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
            await using var updates = LinkObservation.WatchAsync(session, token => LinkRunner.RunAsync(session, operation, token), limit.Token).GetAsyncEnumerator(limit.Token);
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

    /// <summary>A database that changes during every evaluation still publishes rows, without claiming a newer version than they have.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublishesWhileCommitsNeverStop()
    {
        const int evaluations = 4;
        await using var session = SourceFactory.CreateMemory(1);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        _ = await session.ExecuteAsync("CREATE TABLE items(id INTEGER)", limit.Token);
        var operation = new SharedOperation(OperationName, "SELECT count(*) AS n FROM items", false);
        var runs = 0;
        await using var updates = LinkObservation.WatchAsync(
            session,
            async token =>
            {
                runs++;
                var answer = await LinkRunner.RunAsync(session, operation, token);
                _ = await session.ExecuteAsync("INSERT INTO items VALUES (1)", token);
                return answer;
            },
            limit.Token).GetAsyncEnumerator(limit.Token);
        await Assert.That(await updates.MoveNextAsync()).IsTrue();
        await Assert.That(runs).IsEqualTo(evaluations);
        await Assert.That(updates.Current.Version).IsEqualTo(session.Snapshot.Version - 1);
        await Assert.That(Encoding.UTF8.GetString(updates.Current.Rows.Span)).IsEqualTo("[{\"n\":3}]");
        var version = updates.Current.Version;
        await Assert.That(await updates.MoveNextAsync()).IsTrue();
        await Assert.That(updates.Current.Version).IsGreaterThan(version);
    }

    /// <summary>A commit that is reported after its rows were read does not publish them twice, and either token ends the observation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsRowsThatWerePublished()
    {
        const int evaluations = 3;
        await using var session = SourceFactory.CreateMemory(1);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var enumeration = new CancellationTokenSource();
        _ = await session.ExecuteAsync("CREATE TABLE items(id INTEGER)", limit.Token);
        var operation = new SharedOperation(OperationName, "SELECT count(*) AS n FROM items", false);
        var repeated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;
        await using var updates = LinkObservation.WatchAsync(
            session,
            async token =>
            {
                runs++;
                if (runs == 1)
                {
                    _ = await session.ExecuteAsync("INSERT INTO items VALUES (1)", token);
                }

                var answer = await LinkRunner.RunAsync(session, operation, token);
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
