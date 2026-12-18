// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared extraction types and document embedding.</summary>
public sealed class JsonExtractionCompositionTests
{
    /// <summary>Preserves extraction identity across derived projections.</summary>
    /// <param name="expression">Extraction expression.</param>
    /// <param name="type">Expected declaration.</param>
    /// <param name="json">Expected embedded result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_extract('{\"a\":[1]}', '$.a')", "JSON", "[[1]]")]
    [Arguments("json_extract_path('{\"a\":true}', '$.a')", "JSON", "[true]")]
    [Arguments("json_value('{\"a\":\"x\"}', '$.a')", "JSON", "[\"x\"]")]
    [Arguments("json_value('[1]', '$')", "JSON", "[null]")]
    [Arguments("json_extract(NULL, '$')", "JSON", "[null]")]
    [Arguments("json_extract('{}', NULL)", "JSON", "[null]")]
    [Arguments("json_extract('{}', CAST(NULL AS VARCHAR))", "JSON", "[null]")]
    [Arguments("json_extract('{}', CAST(NULL AS VARCHAR[]))", "JSON[]", "[null]")]
    [Arguments("json_extract('{}', 1)", "JSON", "[null]")]
    [Arguments("json_extract('{}', concat('$', '.a'))", "JSON", "[null]")]
    [Arguments("json_extract('{}', '$.missing')", "JSON", "[null]")]
    [Arguments("json_extract('null', '$')", "JSON", "[null]")]
    [Arguments("json_extract('[1,true,null]', '$[*]')", "JSON[]", "[[1,true,null]]")]
    [Arguments("json_extract('[]', '$[*]')", "JSON[]", "[[]]")]
    [Arguments("json_extract('{\"a\":1}', ['a','missing'])", "JSON[]", "[[1,null]]")]
    [Arguments("json_extract_string('{\"a\":\"[1]\"}', '$.a')", "VARCHAR", "[\"[1]\"]")]
    [Arguments("json_extract_path_text('[true]', '$[0]')", "VARCHAR", "[\"true\"]")]
    [Arguments("json_extract_string('[1,2]', '$[*]')", "VARCHAR[]", "[[\"1\",\"2\"]]")]
    [Arguments("json_exists('{}', '$.a')", "BOOLEAN", "[false]")]
    [Arguments("json_exists('[1]', '$[*]')", "BOOLEAN[]", "[[true]]")]
    [Arguments("json_extract('{\"*\":1}', '/*')", "JSON", "[1]")]
    public async Task Derived(string expression, string type, string json)
    {
        var sql = $"SELECT typeof(v) AS kind, json_array(v) AS result FROM (SELECT v FROM (SELECT {expression} AS v) a) b";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["kind"]).IsEqualTo(type);
        await Assert.That(row["result"]).IsEqualTo(json);
    }

    /// <summary>Rejects malformed extraction input during constructor evaluation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Malformed() =>
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT json_array(json_extract('bad', '$'))", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
