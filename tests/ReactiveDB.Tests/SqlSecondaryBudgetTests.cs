// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the shared calculation budget for hidden secondary ordering keys.</summary>
public sealed class SqlSecondaryBudgetTests
{
    /// <summary>Number of generated rows.</summary>
    private const int RowCount = 257;

    /// <summary>Additions per key that fit the shared budget.</summary>
    private const int BelowBudgetAdditions = 15;

    /// <summary>Additions per key exceeding the shared budget.</summary>
    private const int AboveBudgetAdditions = 16;

    /// <summary>Bounded result count.</summary>
    private const int PageSize = 19;

    /// <summary>Full sort operators.</summary>
    private const string SortPlan = "scan, sort, projection";

    /// <summary>Bounded sort operators.</summary>
    private const string TopPlan = "scan, top n, projection";

    /// <summary>Multiple hidden keys share the instruction budget across full and bounded sorts.</summary>
    /// <param name="additions">Binary additions per secondary key.</param>
    /// <param name="limited">Whether to retain a bounded page.</param>
    /// <param name="plan">Expected lowering decision.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BelowBudgetAdditions, false, SortPlan)]
    [Arguments(BelowBudgetAdditions, true, TopPlan)]
    [Arguments(AboveBudgetAdditions, false, SqlVectorizedFixture.None)]
    [Arguments(AboveBudgetAdditions, true, SqlVectorizedFixture.None)]
    public async Task HiddenSecondaryKeysShareCalculationBudget(int additions, bool limited, string plan)
    {
        var db = await SqlVectorizedFixture.CreateAsync(RowCount);

        // Each key uses one DOUBLE input plus two instructions per addition.
        // Two 31-instruction keys fit; two 33-instruction keys exceed 64 together.
        var first = $"d{string.Concat(Enumerable.Repeat(" + 1.0", additions))}";
        var second = $"d{string.Concat(Enumerable.Repeat(" - 2.0", additions))}";
        var sql = $"SELECT b FROM t ORDER BY k, ({first}) DESC NULLS FIRST, ({second}) ASC NULLS LAST, b";
        if (limited)
        {
            sql += $" LIMIT {PageSize}";
        }

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(limited ? PageSize : RowCount);
    }
}
