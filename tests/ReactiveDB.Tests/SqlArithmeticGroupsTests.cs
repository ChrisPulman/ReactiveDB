// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic selections with computed and mixed grouping inputs.</summary>
public sealed class SqlArithmeticGroupsTests
{
    /// <summary>Input count spanning multiple batches and a partial tail.</summary>
    private const int RowCount = 4099;

    /// <summary>Grouped arithmetic input after an outer filter.</summary>
    private const string OuterPlan = "scan, filter, computed input, grouped aggregate";

    /// <summary>Grouped arithmetic input after an aggregate-local filter.</summary>
    private const string LocalPlan = "scan, aggregate filter, computed input, grouped aggregate";

    /// <summary>Grouped arithmetic input after both selection stages.</summary>
    private const string CombinedPlan = "scan, filter, aggregate filter, computed input, grouped aggregate";

    /// <summary>Arithmetic predicates and computed grouping preserve all execution path results.</summary>
    /// <param name="sql">Query with arithmetic filtering and grouping.</param>
    /// <param name="plan">Expected lowering label.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a % 3 AS key, s, g, COUNT(*) AS n FROM t WHERE a + 1 > 0 GROUP BY a % 3,s,g HAVING COUNT(*) > 0", OuterPlan)]
    [Arguments("SELECT a % 3 AS key, s, SUM(a + 1) AS total FROM t WHERE a * 2 >= -50 GROUP BY a % 3,s HAVING COUNT(*) > 1", OuterPlan)]
    [Arguments("SELECT k,s,COUNT(*) FILTER (WHERE a % 2 = 0) AS n FROM t GROUP BY k,s HAVING COUNT(*) > 0", SqlVectorizedFixture.LocalGrouped)]
    [Arguments("SELECT k + 1 AS key,s,SUM(a + 1) FILTER (WHERE a % 2 = 0) AS total FROM t GROUP BY k + 1,s HAVING COUNT(*) > 0", LocalPlan)]
    [Arguments("SELECT k + 1 AS key,s,g,COUNT(a + 1) FILTER (WHERE a * 2 > 0) AS n FROM t WHERE a + 2 > 0 GROUP BY k + 1,s,g HAVING COUNT(*) > 0", CombinedPlan)]
    public async Task GroupedArithmeticMatchesScalarPaths(string sql, string plan)
    {
        var database = await SqlVectorizedFixture.CreateAsync(RowCount);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Length > 0).IsTrue();
    }

    /// <summary>Empty selections retain a valid grouped plan with no fabricated groups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyArithmeticSelection()
    {
        var database = await SqlVectorizedFixture.CreateAsync(RowCount);
        const string sql = "SELECT k + 1 AS key,s,COUNT(a + 1) FILTER (WHERE a * 2 > 0) AS n "
            + "FROM t WHERE a + 1 > 1000 GROUP BY k + 1,s HAVING COUNT(*) > 0";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, CombinedPlan);
        await Assert.That(result).IsEqualTo(string.Empty);
    }
}
