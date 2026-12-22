// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks text predicate lowering across durable snapshots.</summary>
public sealed class VectorTextRecoveryTests
{
    /// <summary>Expected lowering for a filtered global aggregate.</summary>
    private const string FilteredAggregate = "scan, filter, aggregate";

    /// <summary>Expected lowering for an aggregate-local filter.</summary>
    private const string LocalAggregate = "scan, aggregate filter, aggregate";

    /// <summary>Preserves length, position and pair predicates through replay and checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PersistedTextPredicates()
    {
        using var root = new TransferRoot();
        var path = root.Combine("text-predicates.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE samples (id INTEGER, label VARCHAR, needle VARCHAR)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (1, 'alpha', 'ph'), (2, 'βa', 'a'), (3, 'abc', NULL), (4, NULL, 'a'), (5, '', '')", token);
            await VerifyAsync(database.Current);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed.Current);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored.Current);
    }

    /// <summary>Checks exact results and lowering for a recovered table with a source alias.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        await CheckAsync(snapshot, "SELECT COUNT(*) AS n FROM samples AS s WHERE LENGTH(label) >= 3", "n=Int64:2;", FilteredAggregate);
        await CheckAsync(snapshot, "SELECT COUNT(*) AS n FROM samples AS s WHERE STRPOS(label, 'a') > 1", "n=Int64:1;", FilteredAggregate);
        await CheckAsync(snapshot, "SELECT COUNT(*) AS n FROM samples AS s WHERE CONTAINS(label, needle)", "n=Int64:3;", FilteredAggregate);
        await CheckAsync(snapshot, "SELECT COUNT(*) FILTER (WHERE CONTAINS(label, needle)) AS n FROM samples AS s", "n=Int64:3;", LocalAggregate);
        await CheckAsync(snapshot, "SELECT COUNT(*) AS n FROM samples AS s WHERE LENGTH(\"label\") >= 3", "n=Int64:2;", null);
    }

    /// <summary>Compares the row engine with both lowered modes and checks an eligible plan.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <param name="sql">Predicate query.</param>
    /// <param name="expected">Expected typed aggregate.</param>
    /// <param name="plan">Expected vector plan, or null for a fallback-capable shape.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseSnapshot snapshot, string sql, string expected, string? plan)
    {
        try
        {
            SqlVectorization.Enabled = false;
            var rows = await TransferRoot.RowsAsync(snapshot, sql);
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]).IsEqualTo(expected);
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Scalar;
            await Assert.That(await TransferRoot.RowsAsync(snapshot, sql)).IsEquivalentTo(rows);
            SqlVectorization.Mode = VectorExecution.Vector;
            await Assert.That(await TransferRoot.RowsAsync(snapshot, sql)).IsEquivalentTo(rows);
            if (plan is not null)
            {
                object? actual = null;
                await foreach (var row in snapshot.QuerySql($"EXPLAIN {sql}", CancellationToken.None))
                {
                    if (Equals(row["explain_key"], SqlVectorizedFixture.Vectorized))
                    {
                        actual = row["explain_value"];
                    }
                }

                await Assert.That(actual).IsEqualTo(plan);
            }
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }
}
