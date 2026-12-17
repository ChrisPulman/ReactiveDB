// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks recursive common types and equality across set operands.</summary>
public sealed class NestedSetTests
{
    /// <summary>Schema type field.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Projected collection label.</summary>
    private const string Field = "value";

    /// <summary>Converts elements before set comparison, including null elements.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="count">Expected result size.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("UNION ALL", 2)]
    [Arguments("UNION", 1)]
    [Arguments("UNION BY NAME", 1)]
    [Arguments("INTERSECT", 1)]
    [Arguments("INTERSECT ALL", 1)]
    [Arguments("EXCEPT", 0)]
    [Arguments("EXCEPT ALL", 0)]
    public async Task NumericLists(string operation, int count)
    {
        var sql = $"SELECT CAST([1,NULL] AS INTEGER[]) AS value {operation} SELECT CAST([1,NULL] AS BIGINT[]) AS value";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        foreach (var row in rows)
        {
            var list = (IList)row[Field]!;
            await Assert.That(list[0]).IsEqualTo((object)1L);
            await Assert.That(list[1]).IsNull();
        }
    }

    /// <summary>Converts numeric elements to the common character type.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CharacterLists()
    {
        const string sql = "SELECT CAST([1,NULL] AS INTEGER[]) AS value UNION SELECT CAST(['1',NULL] AS VARCHAR[]) AS value";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var list = (IList)rows[0][Field]!;
        await Assert.That(list[0]).IsEqualTo("1");
        await Assert.That(list[1]).IsNull();
    }

    /// <summary>Recursively reconciles list and fixed array declarations even without rows.</summary>
    /// <param name="left">Left declaration.</param>
    /// <param name="right">Right declaration.</param>
    /// <param name="expected">Common declaration.</param>
    /// <param name="predicate">Input filter.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("INTEGER[]", "BIGINT[]", "BIGINT[]", "TRUE")]
    [Arguments("INTEGER[]", "BIGINT[]", "BIGINT[]", "FALSE")]
    [Arguments("INTEGER[]", "VARCHAR[]", "VARCHAR[]", "FALSE")]
    [Arguments("INTEGER[2]", "BIGINT[2]", "BIGINT[2]", "TRUE")]
    [Arguments("INTEGER[2]", "BIGINT[2]", "BIGINT[2]", "FALSE")]
    [Arguments("INTEGER[]", "BIGINT[2]", "BIGINT[]", "TRUE")]
    [Arguments("INTEGER[2]", "BIGINT[]", "BIGINT[]", "FALSE")]
    public async Task DerivedSchema(string left, string right, string expected, string predicate)
    {
        var sql = $"SELECT CAST([1,NULL] AS {left}) AS value WHERE {predicate} UNION ALL SELECT CAST([1,NULL] AS {right}) AS value WHERE FALSE";
        var schema = await new Database().Current.QuerySql($"DESCRIBE SELECT value AS renamed FROM ({sql}) t", CancellationToken.None).SingleAsync();
        await Assert.That(schema[ColumnType]).IsEqualTo(expected);
    }

    /// <summary>Infers collection constructors without sampling either input.</summary>
    /// <param name="query">Set query.</param>
    /// <param name="expected">Common SQL declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT [1, NULL] AS v WHERE FALSE UNION SELECT CAST([] AS BIGINT[])", "BIGINT[]")]
    [Arguments("SELECT ARRAY_VALUE(1, 2) AS v UNION SELECT ARRAY_VALUE(3)", "INTEGER[2]")]
    [Arguments("SELECT ARRAY_VALUE(NULL) AS v UNION SELECT ARRAY_VALUE(NULL, NULL)", "INTEGER[2]")]
    [Arguments("SELECT [NULL] AS v UNION SELECT ['x']", "VARCHAR[]")]
    [Arguments("SELECT [] AS v UNION SELECT []", "INTEGER[]")]
    [Arguments("SELECT [[1,NULL]] AS v UNION SELECT CAST([[1,NULL]] AS BIGINT[][])", "BIGINT[][]")]
    public async Task Constructors(string query, string expected)
    {
        var schema = await new Database().Current.QuerySql($"DESCRIBE SELECT v FROM ({query}) t", CancellationToken.None).SingleAsync();
        await Assert.That(schema[ColumnType]).IsEqualTo(expected);
    }

    /// <summary>Rejects values shorter than the common fixed width.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task IncompatibleWidths()
    {
        const string sql = "SELECT ARRAY_VALUE(1) AS v UNION ALL SELECT ARRAY_VALUE(1, 2)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Defaults an untyped computed null inside a materialized list to integer.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ComputedNulls()
    {
        var db = new Database();
        await db.ExecuteSqlAsync("CREATE TABLE computed AS SELECT [NULLIF(1+0,1)] AS v", CancellationToken.None);
        var schema = await db.Current.QuerySql("DESCRIBE computed", CancellationToken.None).SingleAsync();
        await Assert.That(schema[ColumnType]).IsEqualTo("INTEGER[]");
    }

    /// <summary>Reconciles nested lists and removes recursively equal duplicates.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NestedLists()
    {
        const string sql = "SELECT CAST([[1,NULL],[]] AS INTEGER[][]) AS value UNION SELECT CAST([[1,NULL],[]] AS BIGINT[][]) AS value";
        var db = new Database();
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var list = (IList)rows[0][Field]!;
        var inner = (IList)list[0]!;
        await Assert.That(inner[0]).IsEqualTo((object)1L);
        await Assert.That(inner[1]).IsNull();
        await Assert.That(((IList)list[1]!).Count).IsEqualTo(0);
        var schema = await db.Current.QuerySql($"DESCRIBE SELECT value FROM ({sql}) t WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema[ColumnType]).IsEqualTo("BIGINT[][]");
    }
}
