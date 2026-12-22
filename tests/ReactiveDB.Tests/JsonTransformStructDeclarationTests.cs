// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declarations inferred from JSON transformation struct schemas.</summary>
public sealed class JsonTransformStructDeclarationTests
{
    /// <summary>Retains the nested struct and list types even when no non-null result is available.</summary>
    /// <param name="function">JSON transformation function.</param>
    /// <param name="json">Literal JSON input.</param>
    /// <param name="predicate">Predicate controlling whether the table receives a row.</param>
    /// <param name="rowCount">Expected number of rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("json_transform", "null", "FALSE", 0)]
    [Arguments("json_transform", "null", "TRUE", 1)]
    [Arguments("from_json", "null", "FALSE", 0)]
    [Arguments("from_json", "null", "TRUE", 1)]
    public async Task Ctas_NestedStruct_DeclaresSchemaWithoutNonNullValues(string function, string json, string predicate, int rowCount)
    {
        var database = new Database();
        const string schema = "{\"profile\":{\"tags\":[\"VARCHAR\"],\"score\":\"BIGINT\"}}";
        await database.ExecuteSqlAsync($"CREATE TABLE transformed AS SELECT {function}('{json}', '{schema}') AS value WHERE {predicate}", CancellationToken.None);

        var declaration = await database.Current.QuerySql("SELECT type FROM pragma_table_info('transformed') WHERE cid = 0", CancellationToken.None).SingleAsync();
        await Assert.That(declaration["type"]).IsEqualTo("STRUCT(profile STRUCT(tags VARCHAR[], score BIGINT))");
        var rows = await database.Current.QuerySql("SELECT value FROM transformed", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        if (rowCount == 1)
        {
            await Assert.That(rows[0]["value"]).IsNull();
        }
    }
}
