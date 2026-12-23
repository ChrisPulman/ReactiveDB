// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer declarations for array dimension inspection independently of values.</summary>
public sealed class ListDimensionsSchemaTests
{
    /// <summary>Declared SQL result type.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Checks TYPEOF and CTAS for empty, null and missing-dimension results.</summary>
    /// <param name="expression">Dimension inspection expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ARRAY_LOWER(v,1)")]
    [Arguments("ARRAY_UPPER(v,1)")]
    [Arguments("ARRAY_LENGTH(v,1)")]
    [Arguments("ARRAY_NDIMS(v)")]
    [Arguments("ARRAY_LOWER(v,3)")]
    [Arguments("ARRAY_UPPER(v,3)")]
    [Arguments("ARRAY_LENGTH(v,3)")]
    public async Task DimensionsRetainIntegerDeclarations(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE source(v INTEGER[][])", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {expression} AS value FROM source", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (NULL)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE null_result AS SELECT {expression} AS value FROM source", CancellationToken.None);
        foreach (var table in new[] { "empty_result", "null_result" })
        {
            var schema = await database.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).SingleAsync();
            await Assert.That(schema["column_type"]).IsEqualTo(IntegerType);
        }

        var nullRow = await database.Current.QuerySql($"SELECT typeof({expression}) AS kind,{expression} AS value FROM source", CancellationToken.None).SingleAsync();
        await Assert.That(nullRow["kind"]).IsEqualTo(IntegerType);
        await Assert.That(nullRow["value"]).IsNull();
        var empty = await database.Current.QuerySql("SELECT * FROM empty_result", CancellationToken.None).ToArrayAsync();
        await Assert.That(empty).IsEmpty();
        _ = await database.ExecuteSqlAsync("DELETE FROM source", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES ([[1,2],[3,4]])", CancellationToken.None);
        var populated = await database.Current.QuerySql($"SELECT typeof({expression}) AS kind FROM source", CancellationToken.None).SingleAsync();
        await Assert.That(populated["kind"]).IsEqualTo(IntegerType);
    }
}
