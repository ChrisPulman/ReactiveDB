// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks common scalar types across SQL set operations.</summary>
public sealed class ScalarSetTests
{
    /// <summary>Day used for date promotion.</summary>
    private const string Day = "2026-01-02";

    /// <summary>Promotes mixed scalar values to text before producing rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextPromotion()
    {
        await GroupingAssertions.CheckAsync("SELECT 'text' AS v UNION ALL SELECT 1", [["text"], ["1"]]);
        await GroupingAssertions.CheckAsync("SELECT 'text' AS v UNION ALL SELECT TRUE", [["text"], ["true"]]);
        await GroupingAssertions.CheckAsync("SELECT 'text' AS v UNION ALL SELECT DATE '2026-01-02'", [["text"], [Day]]);
    }

    /// <summary>Promotes booleans to integers before duplicate comparison.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BooleanInteger()
    {
        await GroupingAssertions.CheckAsync("SELECT TRUE AS v UNION SELECT 1", [[1]]);
        await GroupingAssertions.CheckAsync("SELECT FALSE AS v INTERSECT SELECT 0", [[0]]);
        await GroupingAssertions.CheckAsync("SELECT TRUE AS v EXCEPT SELECT 1", []);
    }

    /// <summary>Compares converted text consistently for every distinct operation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConvertedComparison()
    {
        await GroupingAssertions.CheckAsync("SELECT '1' AS v UNION SELECT 1", [["1"]]);
        await GroupingAssertions.CheckAsync("SELECT '1' AS v INTERSECT SELECT 1", [["1"]]);
        await GroupingAssertions.CheckAsync("SELECT '1' AS v EXCEPT SELECT 1", []);
    }

    /// <summary>Promotes dates to timestamps and compares equal midnight values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DateTimestamp()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT DATE '2026-01-02' AS v UNION SELECT TIMESTAMP '2026-01-02 00:00:00'",
            [[DateTime.Parse(Day, System.Globalization.CultureInfo.InvariantCulture)]]);
        await GroupingAssertions.CheckAsync(
            "SELECT CAST('2026-01-02' AS DATE) AS v INTERSECT SELECT CAST('2026-01-02 00:00:00' AS TIMESTAMP)",
            [[DateTime.Parse(Day, System.Globalization.CultureInfo.InvariantCulture)]]);
    }

    /// <summary>Uses declared types even when a branch is empty or null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNull()
    {
        await GroupingAssertions.CheckAsync("SELECT CAST(NULL AS VARCHAR) AS v WHERE FALSE UNION ALL SELECT 1", [["1"]]);
        await GroupingAssertions.CheckAsync("SELECT CAST(NULL AS VARCHAR) AS v UNION ALL SELECT 1", [[null], ["1"]]);
        await GroupingAssertions.CheckAsync("SELECT CAST(NULL AS INTEGER) AS v UNION ALL SELECT TRUE", [[null], [1]]);
        await GroupingAssertions.CheckAsync("SELECT CAST(NULL AS VARCHAR) AS v WHERE FALSE UNION ALL BY NAME SELECT 1 AS v, TRUE AS extra", [["1", true]]);
    }

    /// <summary>Checks invalid conversions during enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidIdentifier()
    {
        const string sql = "SELECT CAST(NULL AS UUID) AS v UNION ALL SELECT 'bad'";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Retains promoted schema through derived tables and nested set expressions.</summary>
    /// <param name="expression">Projected query.</param>
    /// <param name="expected">Expected type name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'x' AS v UNION ALL SELECT 1", "VARCHAR")]
    [Arguments("SELECT NULL AS v", "INTEGER")]
    [Arguments("SELECT 1 AS v FROM range(0) UNION ALL SELECT TRUE", "INTEGER")]
    [Arguments("SELECT TRUE AS v UNION ALL SELECT 1", "INTEGER")]
    [Arguments("SELECT DATE '2026-01-02' AS v UNION ALL SELECT TIMESTAMP '2026-01-02 00:00:00'", "TIMESTAMP")]
    [Arguments("SELECT CAST(NULL AS VARCHAR) AS v WHERE FALSE UNION ALL SELECT 1", "VARCHAR")]
    public async Task NestedSchema(string expression, string expected)
    {
        const string typeColumn = "column_type";
        var row = await new Database().Current.QuerySql($"DESCRIBE SELECT v FROM ({expression}) t", CancellationToken.None).SingleAsync();
        await Assert.That(row[typeColumn]).IsEqualTo(expected);
    }
}
