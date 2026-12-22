// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive struct alignment inside map values across set operands.</summary>
public sealed class StructuralMapStructUnionTests
{
    /// <summary>Expected merged map declaration in left-to-right field order.</summary>
    private const string MergedType = "MAP(BIGINT, STRUCT(a BIGINT, nest STRUCT(x INTEGER, y VARCHAR), b VARCHAR))";

    /// <summary>Typed left null map.</summary>
    private const string LeftNull = "CAST(NULL AS MAP(INTEGER, STRUCT(a INTEGER, nest STRUCT(x INTEGER))))";

    /// <summary>Typed right null map.</summary>
    private const string RightNull = "CAST(NULL AS MAP(BIGINT, STRUCT(nest STRUCT(y VARCHAR), b VARCHAR, a BIGINT)))";

    /// <summary>Projected map column name.</summary>
    private const string MapColumn = "m";

    /// <summary>CTAS tables used for declaration checks.</summary>
    private static readonly string[] SchemaTables = ["empty_maps", "null_maps"];

    /// <summary>Promotes keys and shared fields while padding missing fields at both struct depths.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnionAlignsMapValueFields()
    {
        const int second = 2;
        const int third = 3;
        const int seven = 7;
        const int nine = 9;
        const string sql = "SELECT CAST(MAP([1,2], [STRUCT_PACK(a := 7, nest := STRUCT_PACK(x := 9)), NULL]) "
            + "AS MAP(INTEGER, STRUCT(a INTEGER, nest STRUCT(x INTEGER)))) AS m UNION ALL "
            + "SELECT CAST(MAP([3::BIGINT], [STRUCT_PACK(nest := STRUCT_PACK(y := 'yes'), b := 'right', a := 8::BIGINT)]) "
            + "AS MAP(BIGINT, STRUCT(nest STRUCT(y VARCHAR), b VARCHAR, a BIGINT))) AS m";
        var db = new Database();
        var token = CancellationToken.None;
        var description = await db.Current.QuerySql($"DESCRIBE {sql}", token).SingleAsync();
        await Assert.That(description["column_type"]).IsEqualTo(MergedType);
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(second);

        var firstMap = (SqlMap)rows[0][MapColumn]!;
        await Assert.That(firstMap.Count).IsEqualTo(second);
        await Assert.That(firstMap[0].Key).IsEqualTo(1L);
        await Assert.That(firstMap[1].Key).IsEqualTo((long)second);
        await Assert.That(firstMap[1].Value).IsNull();
        var first = (IReadOnlyDictionary<string, object?>)firstMap[0].Value!;
        var firstNested = (IReadOnlyDictionary<string, object?>)first["nest"]!;
        await Assert.That(first["a"]).IsEqualTo((long)seven);
        await Assert.That(first["b"]).IsNull();
        await Assert.That(firstNested["x"]).IsEqualTo(nine);
        await Assert.That(firstNested["y"]).IsNull();

        var secondMap = (SqlMap)rows[1][MapColumn]!;
        await Assert.That(secondMap[0].Key).IsEqualTo((long)third);
        var other = (IReadOnlyDictionary<string, object?>)secondMap[0].Value!;
        var otherNested = (IReadOnlyDictionary<string, object?>)other["nest"]!;
        const long eight = 8;
        await Assert.That(other["a"]).IsEqualTo(eight);
        await Assert.That(other["b"]).IsEqualTo("right");
        await Assert.That(otherNested["x"]).IsNull();
        await Assert.That(otherNested["y"]).IsEqualTo("yes");
    }

    /// <summary>Keeps merged declarations for empty and null-only union inputs.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyAndNullInputsRetainSchema()
    {
        const int pair = 2;
        var db = new Database();
        var token = CancellationToken.None;
        const string nullQuery = $"SELECT {LeftNull} AS m UNION ALL SELECT {RightNull} AS m";
        const string emptyQuery = $"SELECT {LeftNull} AS m WHERE FALSE UNION ALL SELECT {RightNull} AS m WHERE FALSE";
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_maps AS {emptyQuery}", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE null_maps AS {nullQuery}", token);
        foreach (var table in SchemaTables)
        {
            var field = await db.Current.QuerySql($"DESCRIBE {table}", token).SingleAsync();
            await Assert.That(field["column_type"]).IsEqualTo(MergedType);
        }

        var empty = await db.Current.QuerySql("SELECT m FROM empty_maps", token).ToArrayAsync();
        var rows = await db.Current.QuerySql("SELECT m FROM null_maps", token).ToArrayAsync();
        await Assert.That(empty.Length).IsEqualTo(0);
        await Assert.That(rows.Length).IsEqualTo(pair);
        await Assert.That(rows[0][MapColumn]).IsNull();
        await Assert.That(rows[1][MapColumn]).IsNull();
    }
}
