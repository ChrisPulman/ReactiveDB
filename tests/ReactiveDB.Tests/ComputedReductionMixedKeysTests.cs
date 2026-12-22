// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed grouping keys mixed with ordinary nullable keys.</summary>
public sealed class ComputedReductionMixedKeysTests
{
    /// <summary>Plan for computed inputs feeding grouped aggregation.</summary>
    private const string Grouped = "scan, computed input, grouped aggregate";

    /// <summary>Plan for filtered computed inputs feeding grouped aggregation.</summary>
    private const string FilteredGrouped = "scan, filter, computed input, grouped aggregate";

    /// <summary>Expected number of groups in the complete input.</summary>
    private const int GroupCount = 4;

    /// <summary>Expected number of groups after filtering a null integer key.</summary>
    private const int FilteredGroupCount = 3;

    /// <summary>Groups computed integer keys alongside text, integer and double keys across batches.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IntegerExpression_MixedNullableKeysAndHaving()
    {
        var database = await CreateAsync();
        const string sql = "SELECT a + b AS calculated, s, k, d, COUNT(*) AS n FROM t "
            + "GROUP BY a + b, s, k, d HAVING COUNT(*) > 1000";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, Grouped);

        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(GroupCount);
        await Assert.That(result.Contains("calculated=:;s=:;k=Int32:1;d=Double:1.5;n=Int64:1250;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("calculated=Int32:3;s=String:x;k=Int32:1;d=Double:1.5;n=Int64:1250;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("calculated=Int32:4;s=String:x;k=Int32:1;d=:;n=Int64:1250;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("calculated=Int32:4;s=String:y;k=:;d=Double:1.5;n=Int64:1250;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Groups computed double keys after filtering while preserving null keys and HAVING.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DoubleExpression_FilterAndMixedNullableKeys()
    {
        var database = await CreateAsync();
        const string sql = "SELECT s, k, a, d * 2 AS calculated, COUNT(*) AS n FROM t WHERE k = 1 "
            + "GROUP BY s, k, a, d * 2 HAVING COUNT(*) > 1000";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilteredGrouped);

        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(FilteredGroupCount);
        await Assert.That(result.Contains("s=:;k=Int32:1;a=:;calculated=Double:3;n=Int64:1250;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("s=String:x;k=Int32:1;a=Int32:1;calculated=Double:3;n=Int64:1250;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("s=String:x;k=Int32:1;a=Int32:2;calculated=:;n=Int64:1250;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Creates four repeating groups over multiple complete and partial batches.</summary>
    /// <returns>A database containing nullable mixed-key rows.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b INTEGER, s VARCHAR, k INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 4 = 0 THEN NULL WHEN i % 4 = 1 THEN 1 ELSE 2 END, 2, "
            + "CASE WHEN i % 4 = 0 THEN NULL WHEN i % 4 = 3 THEN 'y' ELSE 'x' END, "
            + "CASE WHEN i % 4 = 3 THEN NULL ELSE 1 END, CASE WHEN i % 4 = 2 THEN NULL ELSE 1.5 END FROM range(5000) r(i)",
            CancellationToken.None);
        return database;
    }
}
