// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declarations and values of transformed scalar lists in query-derived tables.</summary>
public sealed class JsonTransformListDeclarationTests
{
    /// <summary>Literal schemas retain their list types for empty sources, nulls, and converted values.</summary>
    /// <param name="function">Transformation function or alias.</param>
    /// <param name="structure">Literal JSON structure.</param>
    /// <param name="input">JSON input with nested lists and nulls.</param>
    /// <param name="type">Expected declared SQL type.</param>
    /// <param name="expected">Expected serialized value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_transform", "[[\"INTEGER\"]]", "[[1,\"2\",null],[],null]", "INTEGER[][]", "[[1,2,null],[],null]")]
    [Arguments("from_json", "[[\"VARCHAR\"]]", "[[\"a\",null],[],null]", "VARCHAR[][]", "[[\"a\",null],[],null]")]
    [Arguments("json_transform_strict", "[[\"BOOLEAN\"]]", "[[true,false],[],null]", "BOOLEAN[][]", "[[true,false],[],null]")]
    [Arguments("from_json_strict", "[[\"DECIMAL(8,2)\"]]", "[[1.25,null],[],null]", "DECIMAL(8,2)[][]", "[[1.25,null],[],null]")]
    public async Task LiteralListSchemaRetainsType(string function, string structure, string input, string type, string expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {function}('{input}', '{structure}') AS v FROM range(0)", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE null_result AS SELECT {function}('null', '{structure}') AS v", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE value_result AS SELECT {function}('{input}', '{structure}') AS v", token);

        foreach (var table in new[] { "empty_result", "null_result", "value_result" })
        {
            var column = await db.Current.QuerySql($"DESCRIBE {table}", token).SingleAsync();
            await Assert.That(column["column_type"]).IsEqualTo(type);
        }

        var empty = await db.Current.QuerySql("SELECT v FROM empty_result", token).ToArrayAsync();
        await Assert.That(empty.Length).IsEqualTo(0);
        var nullRow = await db.Current.QuerySql("SELECT v FROM null_result", token).SingleAsync();
        await Assert.That(nullRow["v"]).IsNull();
        var valueRow = await db.Current.QuerySql("SELECT to_json(v) AS value FROM value_result", token).SingleAsync();
        await Assert.That(valueRow["value"]).IsEqualTo(expected);
    }
}
