// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Boolean declarations for numeric and calendar classification.</summary>
public sealed class IeeeClassificationSchemaTests
{
    /// <summary>Empty and all-null inputs retain Boolean metadata through query and table schemas.</summary>
    /// <param name="function">Classification function.</param>
    /// <param name="type">Declared input type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("isfinite", "DOUBLE")]
    [Arguments("isinf", "DOUBLE")]
    [Arguments("isnan", "DOUBLE")]
    [Arguments("signbit", "DOUBLE")]
    [Arguments("isfinite", "REAL")]
    [Arguments("isinf", "REAL")]
    [Arguments("isnan", "REAL")]
    [Arguments("signbit", "REAL")]
    [Arguments("isfinite", "DATE")]
    [Arguments("isinf", "DATE")]
    [Arguments("isfinite", "TIMESTAMP")]
    [Arguments("isinf", "TIMESTAMP")]
    [Arguments("isfinite", "TIMESTAMPTZ")]
    [Arguments("isinf", "TIMESTAMPTZ")]
    public async Task EmptyAndNullResultsRemainBoolean(string function, string type)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE source_data (v {type})", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO source_data VALUES (NULL)", CancellationToken.None);
        var projection = $"SELECT {function}(v) AS result FROM source_data";
        var row = await database.Current.QuerySql(projection, CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsNull();
        var empty = await database.Current.QuerySql($"{projection} WHERE FALSE", CancellationToken.None).ToArrayAsync();
        await Assert.That(empty).IsEmpty();
        foreach (var query in new[] { projection, $"{projection} WHERE FALSE" })
        {
            var schema = await database.Current.QuerySql($"DESCRIBE {query}", CancellationToken.None).SingleAsync();
            await Assert.That(schema["column_type"]).IsEqualTo("BOOLEAN");
        }

        _ = await database.ExecuteSqlAsync($"CREATE TABLE null_result AS {projection}", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_result AS {projection} WHERE FALSE", CancellationToken.None);
        foreach (var table in new[] { "null_result", "empty_result" })
        {
            var schema = await database.Current.QuerySql($"DESCRIBE SELECT result FROM {table}", CancellationToken.None).SingleAsync();
            await Assert.That(schema["column_type"]).IsEqualTo("BOOLEAN");
        }
    }
}
