// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks common map types and ordered overwrite behavior.</summary>
public sealed class StructuralMapConcatTests
{
    /// <summary>Promoted declaration of the fixture's map operands.</summary>
    private const string MapType = "MAP(BIGINT, DOUBLE)";

    /// <summary>Combines numeric key and value widths before applying later-map precedence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PromotesMultipleOperandsAndOverwrites()
    {
        const long secondKey = 2;
        const long thirdKey = 3;
        const double originalValue = 10;
        const double replacementValue = 20.5;
        const double thirdValue = 30.5;
        var database = await Fixture();
        var pair = await database.Current.QuerySql("SELECT map_concat(a,b) AS m FROM src WHERE a IS NOT NULL", CancellationToken.None).SingleAsync();
        var pairEntries = (IReadOnlyList<KeyValuePair<object, object?>>)pair["m"]!;
        await Assert.That(pairEntries[1].Key).IsEqualTo(secondKey);
        await Assert.That(pairEntries[1].Value).IsEqualTo(replacementValue);
        const string expression = "map_concat(a, NULL, b, c)";
        _ = await database.ExecuteSqlAsync($"CREATE TABLE merged AS SELECT {expression} AS m FROM src WHERE a IS NOT NULL", CancellationToken.None);
        var schema = await database.Current.QuerySql("DESCRIBE merged", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(MapType);
        var row = await database.Current.QuerySql("SELECT m FROM merged", CancellationToken.None).SingleAsync();
        var entries = (IReadOnlyList<KeyValuePair<object, object?>>)row["m"]!;
        const int count = 3;
        await Assert.That(entries.Count).IsEqualTo(count);
        await Assert.That(entries[0].Key).IsEqualTo(1L);
        await Assert.That(entries[0].Value).IsEqualTo(originalValue);
        await Assert.That(entries[1].Key).IsEqualTo(secondKey);
        await Assert.That(entries[1].Value).IsNull();
        await Assert.That(entries[2].Key).IsEqualTo(thirdKey);
        await Assert.That(entries[2].Value).IsEqualTo(thirdValue);
    }

    /// <summary>Preserves a promoted declaration for empty and all-null result sets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullAndEmptyResultsKeepCommonType()
    {
        var database = await Fixture();
        _ = await database.ExecuteSqlAsync("CREATE TABLE empty_result AS SELECT map_concat(a,b,c) AS m FROM src WHERE FALSE", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE null_result AS SELECT map_concat(a,b,c) AS m FROM src WHERE a IS NULL", CancellationToken.None);
        foreach (var table in new[] { "empty_result", "null_result" })
        {
            var schema = await database.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).SingleAsync();
            await Assert.That(schema["column_type"]).IsEqualTo(MapType);
        }

        await Assert.That(await database.Current.QuerySql("SELECT m FROM empty_result", CancellationToken.None).CountAsync()).IsEqualTo(0);
        var row = await database.Current.QuerySql("SELECT m FROM null_result", CancellationToken.None).SingleAsync();
        await Assert.That(row["m"]).IsNull();
    }

    /// <summary>Builds source maps with shared and distinct keys.</summary>
    /// <returns>Database containing typed input maps.</returns>
    private static async Task<Database> Fixture()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE src(a MAP(INTEGER,INTEGER), b MAP(BIGINT,DOUBLE), c MAP(BIGINT,DOUBLE))", CancellationToken.None);
        const string insert = "INSERT INTO src VALUES (NULL,NULL,NULL), "
            + "(map([1,2],[10,20]), map([2::BIGINT,3::BIGINT],[20.5::DOUBLE,30.5::DOUBLE]), map([2::BIGINT],[NULL]))";
        _ = await database.ExecuteSqlAsync(insert, CancellationToken.None);
        return database;
    }
}
