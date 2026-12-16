// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises literal SQL projections without a source table.</summary>
public sealed class SqlLiteralTests
{
    /// <summary>A projected integer.</summary>
    private const int IntegerValue = 42;

    /// <summary>An integer outside the 32-bit range.</summary>
    private const long LongValue = 2_147_483_648L;

    /// <summary>A fractional literal.</summary>
    private const decimal FractionValue = 12.5M;

    /// <summary>The number of rows in the union example.</summary>
    private const int Two = 2;

    /// <summary>Projects an unaliased integer using the literal as its column name.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnaliasedIntegerUsesLiteralAsName()
    {
        var rows = await ReadRowsAsync("SELECT 42");
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0]["42"]).IsEqualTo(IntegerValue);
        await Assert.That(rows[0]["42"]).IsTypeOf<int>();
    }

    /// <summary>Projects numeric literals with their aliases and appropriate types.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NumericLiteralsUseAliasesAndTypes()
    {
        var rows = await ReadRowsAsync("SELECT 42 AS small, 2147483648 AS large, 12.5 AS fraction");
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["small"]).IsEqualTo(IntegerValue);
        await Assert.That(rows[0]["small"]).IsTypeOf<int>();
        await Assert.That(rows[0]["large"]).IsEqualTo(LongValue);
        await Assert.That(rows[0]["large"]).IsTypeOf<long>();
        await Assert.That(rows[0]["fraction"]).IsEqualTo(FractionValue);
        await Assert.That(rows[0]["fraction"]).IsTypeOf<decimal>();
    }

    /// <summary>Preserves commas and escaped quotes inside strings while separating projections.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StringLiteralsPreserveCommasAndEscapedQuotes()
    {
        var rows = await ReadRowsAsync("SELECT 'hello, world' AS greeting, 'it''s fine' AS quoted, '' AS empty");
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["greeting"]).IsEqualTo("hello, world");
        await Assert.That(rows[0]["quoted"]).IsEqualTo("it's fine");
        await Assert.That(rows[0]["empty"]).IsEqualTo(string.Empty);
    }

    /// <summary>Projects boolean and null literals as their corresponding values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BooleanAndNullLiterals()
    {
        var rows = await ReadRowsAsync("SELECT TRUE AS yes, FALSE AS no, NULL AS missing");
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That((bool)rows[0]["yes"]!).IsTrue();
        await Assert.That((bool)rows[0]["no"]!).IsFalse();
        await Assert.That(rows[0].ContainsKey("missing")).IsTrue();
        await Assert.That(rows[0]["missing"]).IsNull();
    }

    /// <summary>Concatenates literal projections while keeping the first operand's names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnionAllCombinesLiteralRows()
    {
        var rows = await ReadRowsAsync("SELECT 42 AS value UNION ALL SELECT 42 AS other");
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[0]["value"]).IsEqualTo(IntegerValue);
        await Assert.That(rows[1]["value"]).IsEqualTo(IntegerValue);
        await Assert.That(rows[1].ContainsKey("other")).IsFalse();
    }

    /// <summary>Rejects incomplete or malformed literal projections.</summary>
    /// <param name="sql">Malformed SQL text.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT 1 AS item, 2 AS ITEM")]
    [Arguments("SELECT 42 AS n junk")]
    [Arguments("SELECT")]
    [Arguments("SELECT 42 AS")]
    [Arguments("SELECT 42,")]
    [Arguments("SELECT 'unfinished")]
    [Arguments("SELECT 42 UNION ALL SELECT")]
    public async Task MalformedProjectionThrowsFormatException(string sql) =>
        await Assert.That(async () => await ReadRowsAsync(sql)).Throws<FormatException>();

    /// <summary>Reads the rows from a fresh database without using LINQ.</summary>
    /// <param name="sql">SQL query to execute.</param>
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
