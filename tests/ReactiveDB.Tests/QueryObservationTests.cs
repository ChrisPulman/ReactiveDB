// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Exercises cold materialized query observations.</summary>
public sealed class QueryObservationTests
{
    /// <summary>Number of snapshots in the finite source.</summary>
    private const int SnapshotCount = 2;

    /// <summary>Simple query.</summary>
    private const string SimpleSql = "SELECT 1";

    /// <summary>Expected answer.</summary>
    private const int Answer = 42;

    /// <summary>Expected file value.</summary>
    private const int FileValue = 7;

    /// <summary>Each subscription evaluates the current committed snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColdSnapshots()
    {
        var database = new Database();
        var signal = database.ObserveQuery("SELECT 42 AS answer", CancellationToken.None);
        var first = await signal.Take(1).CollectArrayAsync();
        var second = await signal.Take(1).CollectArrayAsync();
        await Assert.That(first[0].Version).IsEqualTo(0L);
        await Assert.That(first[0].Rows[0]["answer"]).IsEqualTo(Answer);
        await Assert.That(second[0].Rows.Length).IsEqualTo(1);
    }

    /// <summary>File-backed observation materializes immutable results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileSnapshot()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            await using var database = await DatabaseFile.OpenAsync(Path.Combine(directory, "data.dbrx"), new(), CancellationToken.None);
            var values = await database.ObserveQuery("SELECT 7 AS value", CancellationToken.None).Take(1).CollectArrayAsync();
            await Assert.That(values[0].Rows[0]["value"]).IsEqualTo(FileValue);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Invalid SQL reaches the query error channel.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Failures()
    {
        var database = new Database();
        await Assert.That(static () => ((Database)null!).ObserveQuery(SimpleSql, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => ((DatabaseFile)null!).ObserveQuery(SimpleSql, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => database.ObserveQuery(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => database.ObserveQuery(" ", CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await database.ObserveQuery("invalid sql", CancellationToken.None).Take(1).CollectArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Finite snapshot composition completes and preserves version boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiniteSnapshots()
    {
        var database = new Database();
        var before = database.Current;
        _ = await database.ExecuteSqlAsync("CREATE TABLE items AS SELECT 1 AS id", CancellationToken.None);
        var snapshots = new[] { before, database.Current }.ToAsyncEnumerable();
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var results = await QueryObservationMaterializer.ObserveSnapshots(snapshots, SimpleSql, producer.Token).ToSignal(consumer.Token).CollectArrayAsync();
        await Assert.That(results.Length).IsEqualTo(SnapshotCount);
        await Assert.That(results[0].Version).IsEqualTo(0L);
        await Assert.That(results[1].Version).IsEqualTo(1L);
        var empty = await QueryObservationMaterializer.ObserveSnapshots(Array.Empty<DatabaseSnapshot>().ToAsyncEnumerable(), SimpleSql, CancellationToken.None).ToSignal().CollectArrayAsync();
        await Assert.That(empty.Length).IsEqualTo(0);
    }
}
