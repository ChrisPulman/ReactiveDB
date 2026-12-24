// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies expression declarations and recursive conversion in UNPIVOT.</summary>
public sealed class UnpivotDeclarationTests
{
    /// <summary>Number of metrics in a complete pair.</summary>
    private const int Pair = 2;

    /// <summary>Output declaration field.</summary>
    private const string TypeField = "column_type";

    /// <summary>Checks declared conversions without reading any input values.</summary>
    /// <param name="axis">Expressions to place in one value position.</param>
    /// <param name="expected">Common output declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a::BIGINT,b", "BIGINT")]
    [Arguments("a,b::DOUBLE", "DOUBLE")]
    [Arguments("CAST(a AS VARCHAR),b::VARCHAR", "VARCHAR")]
    [Arguments("a::INTEGER[],b::BIGINT[]", "BIGINT[]")]
    [Arguments("a::MAP(INTEGER, INTEGER[]),b::MAP(BIGINT, DOUBLE[])", "MAP(BIGINT, DOUBLE[])")]
    [Arguments("a::STRUCT(x INTEGER),b::STRUCT(x BIGINT)", "STRUCT(x BIGINT)")]
    public async Task EmptyExpressions(string axis, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE wide (a INTEGER, b INTEGER)", default);
        var sql = $"DESCRIBE UNPIVOT wide ON {axis} INTO NAME metric VALUE amount";
        var schema = await db.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(schema.Length).IsEqualTo(Pair);
        await Assert.That(schema[1][TypeField]).IsEqualTo(expected);
    }

    /// <summary>Converts the direct input using the cast on the other side of the axis.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedPromotion()
    {
        const string sql = "UNPIVOT (SELECT 1::INTEGER AS a, 1::INTEGER AS b, 1::INTEGER AS c) ON a,b::BIGINT,c INTO NAME metric VALUE amount";
        await GroupingAssertions.CheckAsync(sql, [["a", 1L], ["b", 1L], ["c", 1L]]);
    }

    /// <summary>Uses field names to align heterogeneous structs and read them in the outer query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StructFields()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE wide (a STRUCT(x INTEGER), b STRUCT(y VARCHAR, x BIGINT))", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO wide VALUES ({'x':1}, {'y':'ok', 'x':2})", default);
        const string sql = "SELECT amount.x AS x, amount.y AS y FROM (UNPIVOT wide ON a,b INTO NAME metric VALUE amount) u";
        var rows = await db.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Pair);
        await Assert.That(rows[0]["x"]).IsEqualTo(1L);
        await Assert.That(rows[0]["y"]).IsNull();
        await Assert.That(rows[1]["x"]).IsEqualTo((long)Pair);
        await Assert.That(rows[1]["y"]).IsEqualTo("ok");
    }

    /// <summary>Tracks independent promoted field schemas for both value slots.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedStructDeclarations()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE wide (a STRUCT(x INTEGER), b STRUCT(y INTEGER), c STRUCT(x BIGINT), d STRUCT(y DOUBLE))", default);
        const string sql = "DESCRIBE UNPIVOT wide ON (a,b),(c,d) INTO NAME metric VALUE first_value,second_value";
        var schema = await db.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(schema[1][TypeField]).IsEqualTo("STRUCT(x BIGINT)");
        await Assert.That(schema[Pair][TypeField]).IsEqualTo("STRUCT(y DOUBLE)");
    }

    /// <summary>Widens keys and nested elements while retaining null list entries and null map values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedMaps()
    {
        const string sql = "UNPIVOT (SELECT MAP([1,2], [[1,NULL], NULL]) AS a, MAP([1,2], [[1,NULL], NULL]) AS b) "
            + "ON a::MAP(INTEGER, INTEGER[]),b::MAP(BIGINT, DOUBLE[]) INTO NAME metric VALUE amount";
        var rows = await new Database().Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Pair);
        foreach (var row in rows)
        {
            var map = (SqlMap)row["amount"]!;
            await Assert.That(map[0].Key).IsEqualTo(1L);
            await Assert.That(map[1].Key).IsEqualTo((long)Pair);
            var values = (IReadOnlyList<object?>)map[0].Value!;
            await Assert.That(values[0]).IsEqualTo(1D);
            await Assert.That(values[1]).IsNull();
            await Assert.That(map[1].Value).IsNull();
        }
    }
}
