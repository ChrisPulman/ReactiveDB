// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises simple CASE expressions over SQL values and columns.</summary>
public sealed class SqlSimpleCaseTests
{
    /// <summary>The name of the projected CASE expression.</summary>
    private const string Label = "label";

    /// <summary>The third row position.</summary>
    private const int ThirdIndex = 2;

    /// <summary>The number of rows in the test series.</summary>
    private const int RowCount = 3;

    /// <summary>The value of the selected branch.</summary>
    private const int SelectedValue = 7;

    /// <summary>Tests branch order, null comparisons, quoting and fallback values.</summary>
    /// <param name="expression">The CASE expression to evaluate.</param>
    /// <param name="expected">The expected result.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("case 2 when null then 'missing' when 2 then 'two' end", "two")]
    [Arguments("case when (1 = 2 or 2 = 2) then 'yes' end", "yes")]
    [Arguments("if((TRUE AND NOT FALSE), 'yes', 1 // 0)", "yes")]
    [Arguments("IF(NULL, 1 // 0, 'fallback')", "fallback")]
    [Arguments("IF(TRUE, IF(FALSE, 'wrong', 'correct'), 'wrong')", "correct")]
    [Arguments("IF(2 BETWEEN 1 AND 3, 'ok', 'no')", "ok")]
    [Arguments("CASE 2 WHEN 1 THEN 'one' WHEN 2 THEN 'two' ELSE 'other' END", "two")]
    [Arguments("CASE 2 WHEN 2 THEN 'first' WHEN 2 THEN 'second' ELSE 'other' END", "first")]
    [Arguments("CASE 9 WHEN 1 THEN 'one' ELSE 'other' END", "other")]
    [Arguments("CASE NULL WHEN NULL THEN 'matched' ELSE 'unknown' END", "unknown")]
    [Arguments("CASE 'O''Brien' WHEN 'O''Brien' THEN 'yes' ELSE 'no' END", "yes")]
    [Arguments("CASE 'WHEN END' WHEN 'WHEN END' THEN 'quoted' ELSE 'other' END", "quoted")]
    public async Task ChoosesMatchingBranch(string expression, string expected)
    {
        var result = await ReadRowsAsync($"SELECT {expression} AS label");
        await Assert.That(result.Count).IsEqualTo(1);
        await Assert.That(result[0][Label]).IsEqualTo(expected);
    }

    /// <summary>Returns null when no branch matches and ELSE is absent.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MissingElseReturnsNull()
    {
        var rows = await ReadRowsAsync("SELECT CASE 1 WHEN 2 THEN 'match' END AS label");
        await Assert.That(rows[0][Label]).IsNull();
    }

    /// <summary>Compares a 64-bit series value with integer literals.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NumericValuesCompareAcrossWidths()
    {
        const string sql = "SELECT CASE i WHEN 0 THEN 'zero' WHEN 1 THEN 'one' ELSE 'other' END AS label FROM range(3) t(i) ORDER BY i";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(RowCount);
        await Assert.That(rows[0][Label]).IsEqualTo("zero");
        await Assert.That(rows[1][Label]).IsEqualTo("one");
        await Assert.That(rows[ThirdIndex][Label]).IsEqualTo("other");
    }

    /// <summary>Evaluates nested CASE expressions in matching branches.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedCases()
    {
        const string sql = "SELECT CASE 1 WHEN 1 THEN CASE 2 WHEN 2 THEN 'inside' ELSE 'inner' END ELSE 'outer' END AS label";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows[0][Label]).IsEqualTo("inside");
    }

    /// <summary>Avoids evaluating a later matching branch after the first match.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DoesNotEvaluateUnselectedBranch()
    {
        const string sql = "SELECT CASE 1 WHEN 1 THEN 7 WHEN 1 THEN 1 // 0 ELSE 1 // 0 END AS label";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows[0][Label]).IsEqualTo(SelectedValue);
    }

    /// <summary>Reads query rows without requiring asynchronous LINQ operators.</summary>
    /// <param name="sql">The SQL statement.</param>
    /// <returns>The query rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
