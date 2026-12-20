// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks decoded quoted projection names and rejection of malformed aliases.</summary>
public sealed class SqlQuotedProjectionAliasTests
{
    /// <summary>Projected value and input row count.</summary>
    private const int Two = 2;

    /// <summary>Expected aggregate sum.</summary>
    private const decimal ExpectedSum = 5M;

    /// <summary>Expected aggregate count.</summary>
    private const long ExpectedCount = 2L;

    /// <summary>Checks literal projection aliases preserve their decoded spelling.</summary>
    /// <param name="sql">Aliased projection.</param>
    /// <param name="name">Decoded output name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 2 AS \"v\"", "v")]
    [Arguments("SELECT 2 AS \"two words\"", "two words")]
    [Arguments("SELECT 2 AS \"a\"\"b\"", "a\"b")]
    [Arguments("SELECT 2 AS \"select\"", "select")]
    [Arguments("SELECT 2 AS \"FROM\"", "FROM")]
    [Arguments("SELECT 2 AS \"a,b\"", "a,b")]
    public async Task LiteralAliasesAreDecoded(string sql, string name)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0].ContainsKey(name)).IsTrue();
        await Assert.That(Convert.ToInt32(rows[0][name], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Two);
    }

    /// <summary>Checks quoted names for direct column, expression and aggregate projections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnsExpressionsAndAggregatesDecodeAliases()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (2), (3)", CancellationToken.None);
        var columns = await db.Current.QuerySql(
            "SELECT a AS \"direct value\", a + 1 AS \"a\"\"b\" FROM t",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(columns.Length).IsEqualTo(Two);
        await Assert.That(columns[0].ContainsKey("direct value")).IsTrue();
        await Assert.That(columns[0].ContainsKey("a\"b")).IsTrue();
        await Assert.That(Convert.ToInt32(columns[0]["direct value"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Two);
        var aggregate = await db.Current.QuerySql(
            "SELECT SUM(a) AS \"sum value\", COUNT(*) AS \"select\" FROM t",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(aggregate.Length).IsEqualTo(1);
        await Assert.That(aggregate[0]["sum value"]).IsEqualTo((object)ExpectedSum);
        await Assert.That(aggregate[0]["select"]).IsEqualTo((object)ExpectedCount);
    }

    /// <summary>Checks unterminated quoted names and trailing alias tokens are rejected.</summary>
    /// <param name="sql">Malformed projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 2 AS \"v")]
    [Arguments("SELECT 2 AS \"v\" trailing")]
    [Arguments("SELECT 2 AS")]
    [Arguments("SELECT 2 AS \"v\"\"")]
    public async Task MalformedAliasesAreRejected(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
