// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed reductions over durable record-backed tables.</summary>
public sealed class ComputedReductionRecoveryTests
{
    /// <summary>Global reduction over a nullable computed input.</summary>
    private const string Global = "SELECT COUNT(a + 1) AS n, SUM(a + 1) AS total, MIN(a + 1) AS low, MAX(a + 1) AS high FROM samples";

    /// <summary>Grouped reduction over the same computed input.</summary>
    private const string Grouped = "SELECT g, COUNT(a + 1) AS n, SUM(a + 1) AS total FROM samples GROUP BY g";

    /// <summary>Preserves results and lowering before and after replay and checkpoint recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DurableComputedReductions()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "computed.dbrx");
        var token = CancellationToken.None;
        try
        {
            string[] global;
            string[] grouped;
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE samples (g INTEGER, a INTEGER)", token);
                _ = await file.ExecuteSqlAsync("INSERT INTO samples VALUES (1, 1), (1, 2), (2, NULL), (2, 4)", token);
                global = await ReadAsync(file.Current, Global, false, VectorExecution.Vector);
                grouped = await ReadAsync(file.Current, Grouped, false, VectorExecution.Vector);
                await Assert.That(global.Length).IsEqualTo(1);
                const int groupCount = 2;
                await Assert.That(grouped.Length).IsEqualTo(groupCount);
                await VerifyAsync(file.Current, global, grouped);
            }

            await using (var replay = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await VerifyAsync(replay.Current, global, grouped);
                await replay.CheckpointAsync(token);
                await VerifyAsync(replay.Current, global, grouped);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            await VerifyAsync(reopened.Current, global, grouped);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Compares scalar and vector lowering with the original row-engine results.</summary>
    /// <param name="snapshot">Durable snapshot.</param>
    /// <param name="global">Original global result.</param>
    /// <param name="grouped">Original grouped results.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot, string[] global, string[] grouped)
    {
        foreach (var mode in new[] { VectorExecution.Scalar, VectorExecution.Vector })
        {
            await Assert.That(await ReadAsync(snapshot, Global, true, mode)).IsEquivalentTo(global);
            await Assert.That(await ReadAsync(snapshot, Grouped, true, mode)).IsEquivalentTo(grouped);
        }

        await CheckPlanAsync(snapshot, Global, "scan, computed input, aggregate");
        await CheckPlanAsync(snapshot, Grouped, "scan, computed input, grouped aggregate");
    }

    /// <summary>Reads results with the requested execution path.</summary>
    /// <param name="snapshot">Durable snapshot.</param>
    /// <param name="sql">Reduction query.</param>
    /// <param name="lowered">Whether lowering is enabled.</param>
    /// <param name="mode">Lowered kernel mode.</param>
    /// <returns>Rows rendered with value types.</returns>
    private static async Task<string[]> ReadAsync(DatabaseSnapshot snapshot, string sql, bool lowered, VectorExecution mode)
    {
        SqlVectorization.Enabled = lowered;
        SqlVectorization.Mode = mode;
        try
        {
            return await TransferRoot.RowsAsync(snapshot, sql);
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }

    /// <summary>Checks the advertised vector lowering for a recovered table.</summary>
    /// <param name="snapshot">Durable snapshot.</param>
    /// <param name="sql">Reduction query.</param>
    /// <param name="expected">Expected plan label.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckPlanAsync(DatabaseSnapshot snapshot, string sql, string expected)
    {
        var rows = await snapshot.QuerySql($"EXPLAIN {sql}", CancellationToken.None).ToArrayAsync();
        object? plan = null;
        foreach (var row in rows)
        {
            if (Equals(row["explain_key"], SqlVectorizedFixture.Vectorized))
            {
                plan = row["explain_value"];
            }
        }

        await Assert.That(plan).IsEqualTo(expected);
    }
}
