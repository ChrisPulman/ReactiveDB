// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate filter isolation and persistence across recovered SQL catalogs.</summary>
public sealed class SqlVectorizedFilterRecoveryTests
{
    /// <summary>Shared total=Decimal:9;selected=Int64:3;empty=null; token.</summary>
    private const string Replayed = "total=Decimal:9;selected=Int64:3;empty=null;";

    /// <summary>Filtered aggregates retain captured snapshots and agree across execution modes after recovery.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FilteredAggregatesSurviveReplayAndCheckpoint()
    {
        using var root = new TransferRoot();
        var path = root.Combine("aggregate-filter.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE samples (value INTEGER)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (1), (2), (3), (NULL)", token);
            var captured = database.Current;
            await VerifyAsync(captured, "total=Decimal:5;selected=Int64:2;empty=null;");
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (4)", token);
            await VerifyAsync(captured, "total=Decimal:5;selected=Int64:2;empty=null;");
            await VerifyAsync(database.Current, Replayed);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed.Current, Replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored.Current, Replayed);
    }

    /// <summary>Checks exact aggregate values, independent lowered execution modes and physical operators.</summary>
    /// <param name="snapshot">Immutable catalog to query.</param>
    /// <param name="expected">Expected typed row.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot, string expected)
    {
        const string sql = "SELECT SUM(value) FILTER (WHERE value > 1) AS total, "
            + "COUNT(*) FILTER (WHERE value >= 2) AS selected, "
            + "SUM(value) FILTER (WHERE value < 0) AS empty FROM samples";
        try
        {
            SqlVectorization.Enabled = false;
            var rows = await TransferRoot.RowsAsync(snapshot, sql);
            await Assert.That(rows).IsEquivalentTo([expected]);
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Scalar;
            await Assert.That(await TransferRoot.RowsAsync(snapshot, sql)).IsEquivalentTo(rows);
            SqlVectorization.Mode = VectorExecution.Vector;
            await Assert.That(await TransferRoot.RowsAsync(snapshot, sql)).IsEquivalentTo(rows);
            var found = false;
            await foreach (var row in snapshot.QuerySql($"EXPLAIN {sql}", CancellationToken.None))
            {
                if (!Equals(row["explain_key"], "vectorized"))
                {
                    continue;
                }

                found = true;
                await Assert.That(row["explain_value"]).IsEqualTo("scan, aggregate filter, aggregate");
            }

            await Assert.That(found).IsTrue();
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }
}
