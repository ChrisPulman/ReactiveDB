// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared types for map combination and membership.</summary>
public sealed class CollectionMapCombineTests
{
    /// <summary>Expected map declaration.</summary>
    private const string MapType = "MAP(VARCHAR, INTEGER)";

    /// <summary>Replacement value for a repeated key.</summary>
    private const int Replacement = 2;

    /// <summary>Column type field from DESCRIBE.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Keys in the dynamically constructed map.</summary>
    private static readonly object?[] Keys = ["x"];

    /// <summary>Values in the dynamically constructed map.</summary>
    private static readonly object?[] Values = [1];

    /// <summary>Persists known map and Boolean declarations for empty, null and populated results.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CombineAndMembership_RetainDeclarations()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE src (a MAP(VARCHAR, INTEGER), b MAP(VARCHAR, INTEGER))", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO src VALUES (NULL, NULL), (MAP(['x'], [1]), MAP(['x'], [2]))", CancellationToken.None);
        const string projection = "MAP_CONCAT(a, NULL, b) AS merged, MAP_CONTAINS_VALUE(a, 1) AS has_value, MAP_CONTAINS_ENTRY(b, 'x', 2) AS has_entry";
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {projection} FROM src WHERE FALSE", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE null_result AS SELECT {projection} FROM src WHERE a IS NULL", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE value_result AS SELECT {projection} FROM src WHERE a IS NOT NULL", CancellationToken.None);

        foreach (var table in new[] { "empty_result", "null_result", "value_result" })
        {
            var columns = await database.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).ToArrayAsync();
            await Assert.That(columns[0][ColumnType]).IsEqualTo(MapType);
            await Assert.That(columns[1][ColumnType]).IsEqualTo("BOOLEAN");
            await Assert.That(columns[2][ColumnType]).IsEqualTo("BOOLEAN");
        }

        var empty = await database.Current.QuerySql("SELECT * FROM empty_result", CancellationToken.None).ToArrayAsync();
        await Assert.That(empty.Length).IsEqualTo(0);
        var nulls = await database.Current.QuerySql("SELECT * FROM null_result", CancellationToken.None).SingleAsync();
        await Assert.That(nulls["merged"]).IsNull();
        await Assert.That(nulls["has_value"]).IsNull();
        await Assert.That(nulls["has_entry"]).IsNull();
        var value = await database.Current.QuerySql("SELECT MAP_EXTRACT_VALUE(merged, 'x') AS v, has_value, has_entry FROM value_result", CancellationToken.None).SingleAsync();
        await Assert.That(value["v"]).IsEqualTo(Replacement);
        await Assert.That((bool)value["has_value"]!).IsTrue();
        await Assert.That((bool)value["has_entry"]!).IsTrue();
    }

    /// <summary>Unknown or incompatible map declarations retain runtime inference without evaluating inputs at binding.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Combine_UnknownOrIncompatibleDeclarations_PreservesRuntimeFallback()
    {
        const string concat = "MAP_CONCAT";
        var reads = 0;
        Func<int, object?> dynamicReader = _ =>
        {
            reads++;
            return SqlMap.Create(Keys, Values);
        };
        var typed = SqlDeclaredReader<int>.Bind(dynamicReader, MapType);
        var incompatible = SqlDeclaredReader<int>.Bind(dynamicReader, "MAP(INTEGER[], INTEGER)");
        var unknownResult = SqlMapCombine.Bind(concat, [typed, dynamicReader]);
        var collection = SqlDeclaredReader<int>.Bind(dynamicReader, "MAP(INTEGER, INTEGER)[]");
        var arrayResult = SqlMapCombine.Bind(concat, [typed, collection]);
        await Assert.That(SqlTypeInspection.Declaration(arrayResult)).IsNull();
        var mixedResult = SqlMapCombine.Bind(concat, [typed, incompatible]);

        await Assert.That(SqlTypeInspection.Declaration(unknownResult)).IsNull();
        await Assert.That(SqlTypeInspection.Declaration(mixedResult)).IsNull();
        await Assert.That(reads).IsEqualTo(0);
        var map = await Assert.That(unknownResult(0)).IsTypeOf<SqlMap>();
        await Assert.That(map!.Count).IsEqualTo(1);
        await Assert.That(reads).IsEqualTo(Replacement);
    }
}
