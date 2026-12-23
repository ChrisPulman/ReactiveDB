// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared union extraction and active-tag preservation.</summary>
public sealed class TaggedExtractTests
{
    /// <summary>Expected active numeric value.</summary>
    private const int ActiveValue = 42;

    /// <summary>Checks canonical tags, active values, inactive nulls and null unions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredActiveAndInactiveMembers()
    {
        var database = await CreateAsync();
        var rows = await database.Current.QuerySql(
            "SELECT UNION_TAG(u) AS tag,UNION_EXTRACT(u,'number') AS n,UNION_EXTRACT(u,'TEXT') AS s FROM tagged ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        object?[][] expected =
        [
            ["Number", ActiveValue, null],
            ["Text", null, "hello"],
            ["Number", null, null],
            [null, null, null],
        ];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["tag"]).IsEqualTo(expected[index][0]);
            await Assert.That(rows[index]["n"]).IsEqualTo(expected[index][1]);
            await Assert.That(rows[index]["s"]).IsEqualTo(expected[index][2]);
        }
    }

    /// <summary>Matches dynamic member names case-insensitively without confusing inactive members.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicNames()
    {
        var database = await CreateAsync();
        var rows = await database.Current.QuerySql(
            "SELECT UNION_EXTRACT(u,requested) AS chosen,UNION_EXTRACT(u,inactive) AS missing FROM tagged ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        object?[] expected = [ActiveValue, "hello", null, null];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["chosen"]).IsEqualTo(expected[index]);
            await Assert.That(rows[index]["missing"]).IsNull();
        }
    }

    /// <summary>Retains the declared extraction type for active, inactive and null operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredExtractionSchema()
    {
        var database = await CreateAsync();
        var schema = await database.Current.QuerySql(
            "DESCRIBE SELECT UNION_EXTRACT(u,'NuMbEr') AS n,UNION_EXTRACT(u,'text') AS s FROM tagged WHERE FALSE",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(schema[0]["column_type"]).IsEqualTo("INTEGER");
        await Assert.That(schema[1]["column_type"]).IsEqualTo("VARCHAR");
    }

    /// <summary>Creates a declared union with canonical mixed-case member names.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE tagged(id INTEGER,u UNION(Number INTEGER,Text VARCHAR),requested VARCHAR,inactive VARCHAR)",
            CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO tagged VALUES (0,UNION_VALUE(number := 42),'nUmBeR','text'),"
            + "(1,UNION_VALUE(TEXT := 'hello'),'tExT','NUMBER'),"
            + "(2,UNION_VALUE(NUMBER := NULL),'number','text'),(3,NULL,'text','number')", CancellationToken.None);
        return database;
    }
}
