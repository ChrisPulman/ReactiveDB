// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests simplified UNPIVOT queries.</summary>
public sealed class UnpivotTests
{
    /// <summary>Second value.</summary>
    private const int Two = 2;

    /// <summary>Third value.</summary>
    private const int Three = 3;

    /// <summary>Fourth value.</summary>
    private const int Four = 4;

    /// <summary>Turns selected columns into named rows while retaining other columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedColumnsBecomeRows()
    {
        const string sql = "UNPIVOT (VALUES (1, 2, 3)) t(id, a, b) ON a, b INTO NAME metric VALUE amount";
        object?[][] expected = [[1, "a", Two], [1, "b", Three]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Omits null values without omitting other values from the same source row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullValuesAreSkipped()
    {
        const string sql = "UNPIVOT (VALUES (1, NULL, 3), (2, 4, NULL), (3, NULL, NULL)) t(id, a, b) ON a, b INTO NAME metric VALUE amount";
        object?[][] expected = [[1, "b", Three], [Two, "a", Four]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Uses aliases as generated names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnAliasesBecomeNames()
    {
        const string sql = "UNPIVOT (VALUES (1, 2, 3)) t(id, a, b) ON a AS alpha, b AS beta INTO NAME metric VALUE amount";
        object?[][] expected = [[1, "alpha", Two], [1, "beta", Three]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Expands a column selector while preserving its excluded column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnsExcludeRetainsKey()
    {
        const string sql = "UNPIVOT (VALUES (1, 2, 3)) t(id, a, b) ON COLUMNS(* EXCLUDE (id)) INTO NAME metric VALUE amount";
        object?[][] expected = [[1, "a", Two], [1, "b", Three]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Reads an unpivot source from a common table expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommonTableExpressionSource()
    {
        const string sql = "WITH source AS (SELECT * FROM (VALUES (1, 2, 3)) t(id, a, b)) "
            + "UNPIVOT source ON a, b INTO NAME metric VALUE amount";
        object?[][] expected = [[1, "a", Two], [1, "b", Three]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Allows an unpivot query inside a SELECT and replays the result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedSelectReplays()
    {
        const string sql = "SELECT metric, amount FROM (UNPIVOT (VALUES (1, 2, 3)) t(id, a, b) "
            + "ON a, b INTO NAME metric VALUE amount) u ORDER BY metric";
        object?[][] expected = [["a", Two], ["b", Three]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }
}
