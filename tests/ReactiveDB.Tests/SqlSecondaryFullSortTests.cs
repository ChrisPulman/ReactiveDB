// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unbounded full sorts with several computed DOUBLE keys.</summary>
public sealed class SqlSecondaryFullSortTests
{
    /// <summary>Enough rows to cross several vector batch boundaries.</summary>
    private const int RowCount = 5000;

    /// <summary>Expected lowering for a computed projection with a full sort.</summary>
    private const string SortPlan = "scan, sort, computed projection";

    /// <summary>Later computed keys resolve primary ties alongside nullable text and BIGINT keys.</summary>
    /// <param name="order">Sort directions and null placement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("p ASC NULLS FIRST, q DESC NULLS LAST, label ASC NULLS LAST, r ASC NULLS FIRST, k DESC NULLS FIRST, id ASC")]
    [Arguments("p DESC NULLS LAST, label DESC NULLS FIRST, q ASC NULLS FIRST, k ASC NULLS LAST, r DESC NULLS LAST, id DESC")]
    [Arguments("p ASC NULLS LAST, q ASC NULLS LAST, r DESC NULLS FIRST, label DESC NULLS LAST, k DESC NULLS LAST, id ASC")]
    public async Task ComputedSecondaryKeysMatchRowEngine(string order)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a DOUBLE, b DOUBLE, c DOUBLE, label VARCHAR, k BIGINT)", token);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 11 = 0 THEN NULL ELSE (i % 3) * 0.5 END, "
            + "CASE WHEN i % 7 = 0 THEN NULL ELSE (i % 5) * 0.25 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE (i % 17) * 0.125 END, "
            + "CASE WHEN i % 19 = 0 THEN NULL ELSE CAST(i % 4 AS VARCHAR) END, "
            + $"CASE WHEN i % 23 = 0 THEN NULL ELSE CAST(i % 9 AS BIGINT) END FROM range({RowCount}) r(i)", token);

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT id, a + a AS p, b + b AS q, c + c AS r, label, k FROM t ORDER BY {order}",
            SortPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(RowCount);
        await Assert.That(result.Contains("p=:;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("q=:;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("r=:;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("k=Int64:", StringComparison.Ordinal)).IsTrue();
    }
}
