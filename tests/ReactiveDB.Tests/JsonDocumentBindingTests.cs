// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks composition and deferred evaluation of typed JSON readers.</summary>
public sealed class JsonDocumentBindingTests
{
    /// <summary>Document values and character values have distinct serialization rules.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Documents()
    {
        const string sql = """
            SELECT json_group_array(json(v)) AS a, json_group_object(k, json(v)) AS o,
                   json_group_array(v) AS t
            FROM (VALUES ('one', '[1]')) data(k,v)
            """;
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo("[[1]]");
        await Assert.That(row["o"]).IsEqualTo("{\"one\":[1]}");
        await Assert.That(row["t"]).IsEqualTo("[\"[1]\"]");
    }

    /// <summary>Both constant list dimensions are retained without evaluating the document.</summary>
    /// <param name="expression">Selection expression.</param>
    /// <param name="expected">SQL declaration.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("json_extract(NULL, ['$[*]', '$.*'])", "JSON[][]")]
    [Arguments("json_extract_string(NULL, ['/a.*', '$.\"a.*\"'])", "VARCHAR[]")]
    [Arguments("json_exists(NULL, '$[*]')", "BOOLEAN[]")]
    [Arguments("json_keys(NULL, '$.*')", "VARCHAR[][]")]
    public async Task ListSelections(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT typeof({expression}) AS v", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(expected);
    }

    /// <summary>A single path and a wildcard can coexist without a uniform declaration.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MixedSelections()
    {
        const string sql = "SELECT json_extract_string('[1,2]', ['$[0]', '$[*]']) AS v";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(SqlJoinKeys.Equal(row["v"], new object?[] { "1", new object?[] { "1", "2" } })).IsTrue();
    }

    /// <summary>Invalid targets remain unevaluated when the source is null.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NullInput()
    {
        const string sql = "SELECT from_json(NULL, '[]') AS v";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsNull();
    }

    /// <summary>Fields outside the SQL identifier grammar remain readable as JSON data.</summary>
    /// <param name="source">Source document.</param>
    /// <param name="target">Literal schema.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("{\"a b\":1}", "{\"a b\":\"INTEGER\"}")]
    [Arguments("{\"a\":{}}", "{\"a\":{}}")]
    [Arguments("[{}]", "[{}]")]
    public async Task NonColumnFields(string source, string target)
    {
        var sql = $"SELECT to_json(from_json('{source}', '{target}')) AS v";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(source);
    }
}
