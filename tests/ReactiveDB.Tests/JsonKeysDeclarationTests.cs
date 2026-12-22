// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks persisted declarations for JSON key selections.</summary>
public sealed class JsonKeysDeclarationTests
{
    /// <summary>Expected populated row count.</summary>
    private const int RowCount = 2;

    /// <summary>Preserves the result shape when a query has no rows or returns null.</summary>
    /// <param name="expression">JSON key expression.</param>
    /// <param name="type">Expected declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_keys('{}')", "VARCHAR[]")]
    [Arguments("json_keys('{}', '$.missing')", "VARCHAR[]")]
    [Arguments("json_keys('{}', NULL)", "VARCHAR[]")]
    [Arguments("json_keys('{}', '$[*]')", "VARCHAR[][]")]
    [Arguments("json_keys('{}', [])", "VARCHAR[][]")]
    [Arguments("json_keys('{}', ['$.missing', NULL])", "VARCHAR[][]")]
    [Arguments("json_keys('{}', ['$[*]'])", "VARCHAR[][][]")]
    public async Task CreateTable_UsesKnownShape(string expression, string type)
    {
        var database = new Database();
        await database.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {expression} AS v WHERE false", CancellationToken.None);
        await database.ExecuteSqlAsync($"CREATE TABLE populated_result AS SELECT {expression} AS v", CancellationToken.None);

        foreach (var table in new[] { "empty_result", "populated_result" })
        {
            var row = await database.Current.QuerySql($"SELECT type FROM pragma_table_info('{table}') WHERE cid = 0", CancellationToken.None).SingleAsync();
            await Assert.That(row["type"]).IsEqualTo(type);
        }
    }

    /// <summary>Allows runtime paths to produce either scalar or wildcard key lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicPaths_PreserveRuntimeShape()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE paths (p VARCHAR)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO paths VALUES ('$'), ('$[*]')", CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT p, json_keys('[{\"x\":1}]', p) AS v FROM paths ORDER BY p", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(SqlJoinKeys.Equal(rows[0]["v"], Array.Empty<object?>())).IsTrue();
        await Assert.That(SqlJoinKeys.Equal(rows[1]["v"], new object?[] { new object?[] { "x" } })).IsTrue();
    }
}
