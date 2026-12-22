// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks filtered pair aggregation across independent immutable snapshots.</summary>
public sealed class SqlVectorPairSnapshotTests
{
    /// <summary>Number of repeated readers of each snapshot.</summary>
    private const int ReaderCount = 8;

    /// <summary>Filtered pair query shared by all readers.</summary>
    private const string Query = "SELECT a, b, COUNT(*) AS n FROM t WHERE a > k GROUP BY a, b";

    /// <summary>Readers retain their own results and plan across updates and cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentReadersRetainSnapshotsAfterUpdates()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b INTEGER, k INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 10, 0), (1, 10, 0), (2, 20, 1), (2, 20, 3), (NULL, 20, 0), (3, NULL, 1)", token);
        var original = db.Current;
        var originalQuery = original.QuerySql(Query, token);
        string[] originalRows = ["a=Int32:1;b=Int32:10;n=Int64:2;", "a=Int32:2;b=Int32:20;n=Int64:1;", "a=Int32:3;b=null;n=Int64:1;"];

        _ = await db.ExecuteSqlAsync("UPDATE t SET k = 0 WHERE a = 2", token);
        _ = await db.ExecuteSqlAsync("UPDATE t SET b = 30 WHERE a = 1", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (4, 40, 1)", token);
        var updated = db.Current;
        string[] updatedRows = ["a=Int32:1;b=Int32:30;n=Int64:2;", "a=Int32:2;b=Int32:20;n=Int64:2;", "a=Int32:3;b=null;n=Int64:1;", "a=Int32:4;b=Int32:40;n=Int64:1;"];

        await VerifyPlanAsync(original);
        await VerifyPlanAsync(updated);
        var readers = new List<Task>();
        for (var index = 0; index < ReaderCount; index++)
        {
            readers.Add(Task.Run(() => VerifyRowsAsync(original, originalRows)));
            readers.Add(Task.Run(() => VerifyRowsAsync(updated, updatedRows)));
        }

        await Task.WhenAll(readers);
        await Assert.That(await originalQuery.ToArrayAsync()).IsEquivalentTo(await original.QuerySql(Query, token).ToArrayAsync());

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await original.QuerySql(Query, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await VerifyRowsAsync(original, originalRows);
        await VerifyRowsAsync(updated, updatedRows);
    }

    /// <summary>Checks all groups against independently calculated expected rows.</summary>
    /// <param name="snapshot">Captured database snapshot.</param>
    /// <param name="expected">Expected rendered rows.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyRowsAsync(DatabaseSnapshot snapshot, string[] expected) =>
        await Assert.That(await TransferRoot.RowsAsync(snapshot, Query)).IsEquivalentTo(expected);

    /// <summary>Checks that the snapshot query uses the filtered grouped vector plan.</summary>
    /// <param name="snapshot">Captured database snapshot.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyPlanAsync(DatabaseSnapshot snapshot)
    {
        var rows = await snapshot.QuerySql($"EXPLAIN {Query}", CancellationToken.None).ToArrayAsync();
        object? plan = null;
        foreach (var row in rows)
        {
            if (Equals(row["explain_key"], SqlVectorizedFixture.Vectorized))
            {
                plan = row["explain_value"];
            }
        }

        await Assert.That(plan).IsEqualTo((object)SqlVectorizedFixture.FilteredGrouped);
    }
}
