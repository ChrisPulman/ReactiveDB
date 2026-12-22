// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks array construction from subquery rows.</summary>
public sealed class QueryArrayTests
{
    /// <summary>Expected ValueName in query results.</summary>
    private const string ValueName = "value";

    /// <summary>Expected ColumnType in query results.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Element type of a range-backed array.</summary>
    private const string BigintList = "BIGINT[]";

    /// <summary>Preserves an empty input's declared element type across schema inspection and CTAS.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyQueryRetainsElementType()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string query = "SELECT ARRAY(SELECT j FROM range(0) t(j)) AS value";
        var description = await db.Current.QuerySql($"DESCRIBE {query}", token).SingleAsync();
        await Assert.That(description[ColumnType]).IsEqualTo(BigintList);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE results AS {query}", token);
        var field = await db.Current.QuerySql("DESCRIBE results", token).SingleAsync();
        await Assert.That(field[ColumnType]).IsEqualTo(BigintList);
        var row = await db.Current.QuerySql("SELECT value FROM results", token).SingleAsync();
        await Assert.That(((IReadOnlyList<object?>)row[ValueName]!).Count).IsEqualTo(0);
    }

    /// <summary>Collects every row in order, including null values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueryCollectsRows()
    {
        const int second = 2;
        const int count = 3;
        const string sql = "SELECT ARRAY(SELECT v FROM (VALUES (1), (NULL), (2)) t(v)) AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var values = (IReadOnlyList<object?>)row[ValueName]!;
        await Assert.That(values.Count).IsEqualTo(count);
        await Assert.That(values[0]).IsEqualTo(1);
        await Assert.That(values[1]).IsNull();
        await Assert.That(values[second]).IsEqualTo(second);
    }

    /// <summary>Reevaluates a correlated array and retains the element type when no outer rows exist.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CorrelatedArraysRetainElementType()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string expression = "ARRAY(SELECT b.j FROM range(3) b(j) WHERE b.j < a.i ORDER BY b.j)";
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {expression} AS value FROM range(0) a(i)", token);
        var field = await db.Current.QuerySql("DESCRIBE empty_result", token).SingleAsync();
        await Assert.That(field[ColumnType]).IsEqualTo(BigintList);
        var rows = await db.Current.QuerySql($"SELECT {expression} AS value FROM range(2) a(i) ORDER BY a.i", token).ToArrayAsync();
        await Assert.That(((IReadOnlyList<object?>)rows[0][ValueName]!).Count).IsEqualTo(0);
        var second = (IReadOnlyList<object?>)rows[1][ValueName]!;
        await Assert.That(second.Count).IsEqualTo(1);
        await Assert.That(second[0]).IsEqualTo(0L);
    }

    /// <summary>Requires one projected column for an array subquery.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsMultipleColumns() =>
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT ARRAY(SELECT 1, 2) AS value", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
}
