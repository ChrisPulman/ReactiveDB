// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL type inspection and declared null preservation.</summary>
public sealed class TypeInspectionTests
{
    /// <summary>Canonical signed integer type.</summary>
    private const string Integer = "INTEGER";

    /// <summary>Canonical wide integer type.</summary>
    private const string BigInteger = "BIGINT";

    /// <summary>Canonical text type.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Untyped null name.</summary>
    private const string Null = "\"NULL\"";

    /// <summary>Checks canonical names, nulls, aliases, and nested inspection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeclaredTypes()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT typeof(1), pg_typeof('abc'), typeof(NULL), pg_typeof(NULL), typeof(NULL::INT8), "
            + "pg_typeof(NULL::DECIMAL(9,2)), typeof(NULL::INT[]), typeof(typeof(NULL)), typeof(CAST('bad' AS INTEGER)), "
            + "typeof(TRY_CAST('bad' AS SMALLINT)), typeof(CASE WHEN true THEN NULL::BIGINT ELSE 1 END)",
            [[Integer, "varchar", Null, "\"null\"", BigInteger, "decimal(9,2)", "INTEGER[]", Text, Integer, "SMALLINT", BigInteger]]);
        await GroupingAssertions.CheckAsync(
            "SELECT typeof(1.23), pg_typeof(123.450), typeof(0.001)",
            [["DECIMAL(3,2)", "decimal(6,3)", "DECIMAL(4,3)"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT typeof(NULL::REAL), typeof(NULL::BOOLEAN), typeof(NULL::DATE), typeof(NULL::UUID), typeof(NULL::BLOB)",
            [["FLOAT", "BOOLEAN", "DATE", "UUID", "BLOB"]]);
    }

    /// <summary>Checks persisted null columns, views, and type stability over populated rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TableDeclarations()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE t(i SMALLINT, d DECIMAL(8,3), s STRUCT(x INT, y VARCHAR, f REAL[], z STRUCT(v REAL)))", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO t VALUES (NULL,NULL,NULL),(2,1.25,NULL)", CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT typeof(i) AS i, pg_typeof(d) AS d, typeof(s) AS s FROM t", CancellationToken.None).ToArrayAsync();
        const int rowCount = 2;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        foreach (var row in rows)
        {
            await Assert.That(row["i"]).IsEqualTo("SMALLINT");
            await Assert.That(row["d"]).IsEqualTo("decimal(8,3)");
            await Assert.That(row["s"]).IsEqualTo("STRUCT(x INTEGER, y VARCHAR, f FLOAT[], z STRUCT(v FLOAT))");
        }

        var computed = await database.Current.QuerySql(
            "SELECT typeof(v) AS v FROM (SELECT UPPER('x') AS v FROM t) q LIMIT 1",
            CancellationToken.None).SingleAsync();
        await Assert.That(computed["v"]).IsEqualTo(Text);
    }

    /// <summary>Checks readers without declared metadata and null runtime results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MappedValues()
    {
        object?[] values = [1, null, "hello", 2L, true];
        string[] names = [Integer, Null, Text, BigInteger, "BOOLEAN"];
        var columns = new Dictionary<string, Func<object?, object?>> { ["v"] = static value => value };
        var rows = await values.ToAsyncEnumerable().QuerySql("SELECT typeof(v) AS t, pg_typeof(v) AS p FROM inputs", columns).ToArrayAsync();
        for (var index = 0; index < names.Length; index++)
        {
            await Assert.That(rows[index]["t"]).IsEqualTo(names[index]);
            await Assert.That(rows[index]["p"]).IsEqualTo(names[index].ToLowerInvariant());
        }

        await GroupingAssertions.CheckAsync("SELECT typeof(1+2), pg_typeof(UPPER('x')), typeof(NULL+1), typeof(NULL+NULL)", [[Integer, "varchar", Integer, Null]]);
    }

    /// <summary>Rejects invalid arity during binding.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT typeof()")]
    [Arguments("SELECT pg_typeof(1,2)")]
    public async Task InvalidArity(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
