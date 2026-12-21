// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate membership filters against captured and recovered snapshots.</summary>
public sealed class SqlVectorizedMembershipRecoveryTests
{
    /// <summary>Expected aggregate after inserting the fourth reading.</summary>
    private const string AfterInsert = "total=Decimal:8;selected=Int64:3;";

    /// <summary>Membership and negation filters agree across execution modes and durable recovery.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MembershipFiltersRetainSnapshotAndRecoveryResults()
    {
        using var root = new TransferRoot();
        var path = root.Combine("membership.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE samples (value INTEGER)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (1), (2), (3), (NULL)", token);
            var captured = database.Current;
            await VerifyAsync(captured, "total=Decimal:4;selected=Int64:2;");
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (4)", token);
            await VerifyAsync(captured, "total=Decimal:4;selected=Int64:2;");
            await VerifyAsync(database.Current, AfterInsert);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed.Current, AfterInsert);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored.Current, AfterInsert);
    }

    /// <summary>Compares row, scalar lowered and vector lowered filter results to exact expectations.</summary>
    /// <param name="snapshot">Immutable catalog snapshot.</param>
    /// <param name="expected">Expected typed aggregate row.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot, string expected)
    {
        const string sql = "SELECT SUM(value) AS total, COUNT(*) AS selected FROM samples "
            + "WHERE (NOT (value IN (2)) AND value IN (1, 3, 4, NULL)) OR value NOT IN (1, NULL)";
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
            var found = false;
            await foreach (var row in snapshot.QuerySql($"EXPLAIN {sql}", CancellationToken.None))
            {
                if (!Equals(row["explain_key"], "vectorized"))
                {
                    continue;
                }

                found = true;
                await Assert.That(Convert.ToString(row["explain_value"], System.Globalization.CultureInfo.InvariantCulture)!).Contains("aggregate");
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
