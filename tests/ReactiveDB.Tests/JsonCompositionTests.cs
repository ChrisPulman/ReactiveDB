// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies document identity across JSON constructors and projections.</summary>
public sealed class JsonCompositionTests
{
    /// <summary>Result column label.</summary>
    private const string Result = "result";

    /// <summary>Nested single-item array.</summary>
    private const string NestedArray = "[[1]]";

    /// <summary>Array containing an object.</summary>
    private const string ObjectArray = "[{\"a\":1}]";

    /// <summary>Embeds typed documents while quoting ordinary character values.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected JSON text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_array(json('{\"x\":1}'), '{\"x\":1}')", "[{\"x\":1},\"{\\\"x\\\":1}\"]")]
    [Arguments("json_object('a', json_array(json_object('b', 1)))", "{\"a\":[{\"b\":1}]}")]
    [Arguments("to_json(json_array(1, json('null'), NULL))", "[1,null,null]")]
    [Arguments("json_array(json(NULL), to_json(NULL))", "[null,null]")]
    [Arguments("json_array(json_quote('x'), to_json(true), to_json(2))", "[\"x\",true,2]")]
    [Arguments("json_array(json_object('a', 1, 'a', 2))", "[{\"a\":1,\"a\":2}]")]
    [Arguments("json_array(json('{\"a\":1,\"a\":2}'))", "[{\"a\":1,\"a\":2}]")]
    [Arguments("json_array(json_pretty('[1]'))", "[\"[\\n    1\\n]\"]")]
    [Arguments("json_array(json_merge_patch('{}', '{\"a\":1}'))", ObjectArray)]
    [Arguments("json_array(json_deep_merge('{}', '{\"a\":1}'))", ObjectArray)]
    [Arguments("json_array(json_merge_patch_diff('{\"a\":1}', '{\"a\":2}'))", "[{\"a\":2}]")]
    [Arguments("json_array(CAST('[1]' AS JSON))", NestedArray)]
    [Arguments("json_array(CAST(json('[1]') AS VARCHAR))", "[\"[1]\"]")]
    [Arguments("json_object(json('\"key\"'), json('[1]'))", "{\"\\\"key\\\"\":[1]}")]
    [Arguments("json_array('[1]'::json)", NestedArray)]
    [Arguments("json_array(json_normalize('[1]'))", NestedArray)]
    [Arguments("json_object('a', json_strip_nulls('{\"b\":null,\"c\":[null]}'))", "{\"a\":{\"c\":[null]}}")]
    [Arguments("json_array(json_set('{}', '/a', '1'))", ObjectArray)]
    [Arguments("json_array(json_insert('{}', '/a', '1'))", ObjectArray)]
    [Arguments("json_array(json_replace('{\"a\":2}', '/a', '1'))", ObjectArray)]
    [Arguments("json_array(json_remove('{\"a\":2}', '/a'))", "[{}]")]
    public async Task Compose(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsEqualTo(expected);
    }

    /// <summary>Retains JSON type information through multiple derived projections.</summary>
    /// <param name="expression">Document constructor.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json('[1]')")]
    [Arguments("json_array(1)")]
    [Arguments("to_json([1])")]
    [Arguments("json_merge_patch('[]', '[1]')")]
    [Arguments("json_deep_merge('[]', '[1]')")]
    [Arguments("json_merge_patch_diff('[]', '[1]')")]
    [Arguments("json_normalize('[1]')")]
    [Arguments("json_strip_nulls('[1]')")]
    [Arguments("json_set('[]', '/0', '1')")]
    public async Task Derived(string expression)
    {
        var sql = $"SELECT json_array(v) AS result, typeof(v) AS kind FROM (SELECT v FROM (SELECT {expression} AS v) first_projection) second_projection";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsEqualTo(NestedArray);
        await Assert.That(row["kind"]).IsEqualTo("JSON");
    }

    /// <summary>Distinguishes JSON null from SQL null before constructor serialization.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullIdentity()
    {
        const string Sql = "SELECT j IS NULL AS document_null, s IS NULL AS sql_null, json_array(j, s) AS result FROM (SELECT json('null') AS j, json(NULL) AS s) t";
        var row = await new Database().Current.QuerySql(Sql, CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["document_null"]!).IsFalse();
        await Assert.That((bool)row["sql_null"]!).IsTrue();
        await Assert.That(row[Result]).IsEqualTo("[null,null]");
    }
}
