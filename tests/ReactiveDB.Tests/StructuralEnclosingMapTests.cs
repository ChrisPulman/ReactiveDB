// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive map promotion inside lists and named structures across set operands.</summary>
public sealed class StructuralEnclosingMapTests
{
    /// <summary>Promoted list map declaration.</summary>
    private const string ListType = "MAP(BIGINT, DOUBLE)[]";

    /// <summary>Promoted structure declaration in the left operand field order.</summary>
    private const string StructType = "STRUCT(data MAP(BIGINT, DOUBLE), note VARCHAR)";

    /// <summary>The right map key.</summary>
    private const long Three = 3;

    /// <summary>The left promoted map value.</summary>
    private const double Two = 2;

    /// <summary>The right map value.</summary>
    private const double Four = 4;

    /// <summary>Checks list-of-map CTAS declarations with empty operands and converted runtime child types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsOfMapsPromoteChildren()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE left_input (value MAP(INTEGER, INTEGER)[])", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE right_input (value MAP(BIGINT, DOUBLE)[])", token);
        const string set = "SELECT value FROM left_input UNION ALL SELECT value FROM right_input";
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_result AS {set}", token);
        await CheckTypeAsync(db, "empty_result", ListType);
        _ = await db.ExecuteSqlAsync("INSERT INTO left_input VALUES ([MAP([1],[2])])", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO right_input VALUES ([MAP([3],[4e0])])", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE populated AS {set}", token);
        await CheckTypeAsync(db, "populated", ListType);
        var rows = await db.Current.QuerySql("SELECT map_keys(value[1])[1] AS key, map_extract_value(value[1],map_keys(value[1])[1]) AS item FROM populated", token).ToArrayAsync();
        await Assert.That(rows[0]["key"]).IsEqualTo(1L);
        await Assert.That(rows[0]["item"]).IsEqualTo(Two);
        await Assert.That(rows[1]["key"]).IsEqualTo(Three);
        await Assert.That(rows[1]["item"]).IsEqualTo(Four);
    }

    /// <summary>Named structure alignment recursively promotes maps despite reversed source field order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StructMapsAlignFieldsByName()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE left_input (value STRUCT(data MAP(INTEGER, INTEGER), note VARCHAR))", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE right_input (value STRUCT(note VARCHAR, data MAP(BIGINT, DOUBLE)))", token);
        const string set = "SELECT value FROM left_input UNION ALL SELECT value FROM right_input";
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_result AS {set}", token);
        await CheckTypeAsync(db, "empty_result", StructType);
        _ = await db.ExecuteSqlAsync("INSERT INTO left_input VALUES ({'data':MAP([1],[2]),'note':'left'})", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO right_input VALUES ({'note':'right','data':MAP([3],[4e0])})", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE populated AS {set}", token);
        await CheckTypeAsync(db, "populated", StructType);
        var rows = await db.Current.QuerySql("SELECT value.note AS note, map_keys(value.data)[1] AS key, map_values(value.data)[1] AS item FROM populated", token).ToArrayAsync();
        await Assert.That(rows[0]["note"]).IsEqualTo("left");
        await Assert.That(rows[1]["note"]).IsEqualTo("right");
        await Assert.That(rows[0]["key"]).IsEqualTo(1L);
        await Assert.That(rows[0]["item"]).IsEqualTo(Two);
        await Assert.That(rows[1]["key"]).IsEqualTo(Three);
        await Assert.That(rows[1]["item"]).IsEqualTo(Four);
    }

    /// <summary>Checks the declared type of a single CTAS column.</summary>
    /// <param name="db">Fixture database.</param>
    /// <param name="table">Result table.</param>
    /// <param name="expected">Expected recursive declaration.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckTypeAsync(Database db, string table, string expected)
    {
        var row = await db.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo(expected);
    }
}
