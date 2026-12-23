// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inferred metadata for tagged union scalar functions.</summary>
public sealed class TaggedMetadataTests
{
    /// <summary>Type field of a DESCRIBE result.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Canonical SQL text type.</summary>
    private const string Varchar = "VARCHAR";

    /// <summary>Construction, tag and payload metadata remain available without rows.</summary>
    /// <param name="expression">Tagged union expression.</param>
    /// <param name="expected">Canonical SQL type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION_VALUE(foo := 1)", "UNION(foo INTEGER)")]
    [Arguments("UNION_TAG(UNION_VALUE(foo := 1))", Varchar)]
    [Arguments("UNION_EXTRACT(UNION_VALUE(foo := 1), 'foo')", "INTEGER")]
    [Arguments("UNION_EXTRACT(CAST(UNION_VALUE(foo := 1) AS UNION(foo INTEGER, bar VARCHAR)), 'bar')", Varchar)]
    public async Task DescribeAndTypeof(string expression, string expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        var schema = await db.Current.QuerySql($"DESCRIBE SELECT {expression} AS value WHERE FALSE", token).SingleAsync(token);
        await Assert.That(schema[ColumnType]).IsEqualTo(expected);
        var row = await db.Current.QuerySql($"SELECT TYPEOF({expression}) AS kind", token).SingleAsync(token);
        await Assert.That(row["kind"]).IsEqualTo(expected);
    }

    /// <summary>An inactive declared member yields null while retaining its declared payload type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InactiveMemberIsTypedNull()
    {
        const string expression = "UNION_EXTRACT(CAST(UNION_VALUE(foo := 1) AS UNION(foo INTEGER, bar VARCHAR)), 'bar')";
        var row = await new Database().Current.QuerySql(
            $"SELECT {expression} AS value, TYPEOF({expression}) AS kind",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsNull();
        await Assert.That(row["kind"]).IsEqualTo(Varchar);
    }

    /// <summary>Empty CTAS preserves all three function declarations, including an inactive member.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyTableAsSelect()
    {
        const int columnCount = 4;
        const int activeIndex = 2;
        const int inactiveIndex = 3;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(
            "CREATE TABLE tagged_functions AS SELECT UNION_VALUE(foo := 1) AS choice, "
            + "UNION_TAG(UNION_VALUE(foo := 1)) AS tag, UNION_EXTRACT(UNION_VALUE(foo := 1), 'foo') AS active, "
            + "UNION_EXTRACT(CAST(UNION_VALUE(foo := 1) AS UNION(foo INTEGER, bar VARCHAR)), 'bar') AS inactive WHERE FALSE",
            token);
        var schema = await db.Current.QuerySql("DESCRIBE tagged_functions", token).ToArrayAsync(token);
        await Assert.That(schema.Length).IsEqualTo(columnCount);
        await Assert.That(schema[0][ColumnType]).IsEqualTo("UNION(foo INTEGER)");
        await Assert.That(schema[1][ColumnType]).IsEqualTo(Varchar);
        await Assert.That(schema[activeIndex][ColumnType]).IsEqualTo("INTEGER");
        await Assert.That(schema[inactiveIndex][ColumnType]).IsEqualTo(Varchar);
        await Assert.That(await db.Current.QuerySql("SELECT * FROM tagged_functions", token).AnyAsync(token)).IsFalse();
    }
}
