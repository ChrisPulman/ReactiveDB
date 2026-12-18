// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON editing compatibility fixtures.</summary>
public sealed class JsonEditTests
{
    /// <summary>Edits JSON values.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected JSON.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_set('{\"a\":null}', '$.a', '2')", "{\"a\":2}")]
    [Arguments("json_insert('{\"a\":null}', '$.a', '2')", "{\"a\":null}")]
    [Arguments("json_replace('{}', '$.a', '2')", "{}")]
    [Arguments("json_remove('[1,2,3]', '$[#-1]')", "[1,2]")]
    [Arguments("json_set('[1]', '$[1]', '2')", "[1,2]")]
    [Arguments("json_set('{}', '$', 'null')", "null")]
    [Arguments("json_remove('{}', '$')", null)]
    [Arguments("json_set('{}', '$.x', NULL)", null)]
    [Arguments("json_set('{\"a\":[1]}', '$.a[0]', '123456789012345678901234567890')", "{\"a\":[123456789012345678901234567890]}")]
    [Arguments("json_remove('{\"a\":1}', '$.a')", "{}")]
    [Arguments("json_remove('{}', '$.a')", "{}")]
    [Arguments("json_set('{}', '$.a', '\"2\"')", "{\"a\":\"2\"}")]
    [Arguments("json_replace('{\"a\":1}', '$.a', 'null')", "{\"a\":null}")]
    [Arguments("json_insert('{}', '$.a', 'null')", "{\"a\":null}")]
    [Arguments("json_insert('[1]', '$[0]', '2')", "[1]")]
    [Arguments("json_replace('[1]', '$[0]', '2')", "[2]")]
    [Arguments("json_replace('[1]', '$[2]', '2')", "[1]")]
    [Arguments("json_remove('[1]', '$[2]')", "[1]")]
    [Arguments("json_insert('[1]', '$[1]', '2')", "[1,2]")]
    [Arguments("json_insert('null', '$', '2')", "null")]
    [Arguments("json_replace('null', '$', '2')", "2")]
    [Arguments("json_set('null', '$.a', '2')", "null")]
    [Arguments("json_set('{\"a/b\":{\"~\":1}}', '/a~1b/~0', '2')", "{\"a/b\":{\"~\":2}}")]
    [Arguments("json_set('{\"a.b\":1}', '$.\"a.b\"', '2')", "{\"a.b\":2}")]
    [Arguments("json_remove('[[1,2]]', '$[0][0]')", "[[2]]")]
    [Arguments("json_set('{}', '$.a.b', '2')", "{\"a\":{\"b\":2}}")]
    [Arguments("json_set('{}', '$.a[0].b', '2')", "{\"a\":[{\"b\":2}]}")]
    [Arguments("json_set('{}', '$.a[2]', '2')", "{}")]
    [Arguments("json_set('[]', '$[#].b', '2')", "[{\"b\":2}]")]
    [Arguments("json_set('[1,2]', '$[-1]', '3')", "[1,3]")]
    [Arguments("json_set('[]', '/-', '2')", "[2]")]
    [Arguments("json_set('{}', '$[0]', '2')", "{}")]
    [Arguments("json_set('{\"a\":1}', '$.a.b', '2')", "{\"a\":1}")]
    [Arguments("json_set('{}', '', '2')", "2")]
    [Arguments("json_set('{}', 'a', '2')", "{\"a\":2}")]
    [Arguments("json_set('{}', '$[0].a', '2')", "{}")]
    [Arguments("json_set('1', '$.a.b', '2')", "1")]
    [Arguments("json_set('null', '$.a.b', '2')", "null")]
    [Arguments("json_set('[1]', '$[9999999999999999999]', '2')", "[1]")]
    [Arguments("json_set('[1]', '/x', '2')", "[1]")]
    [Arguments("json_set('{\"a\\\"b\":1}', '$.\"a\\\"b\"', '2')", "{\"a\\\"b\":2}")]
    [Arguments("json_remove('{}', '$.a.b')", "{}")]
    [Arguments("json_replace('{}', '$.a.b', '2')", "{}")]
    [Arguments("json_remove('1', '$.a.b')", "1")]
    public async Task Edit(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid destinations.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_set('{}', '$x', '2')")]
    [Arguments("json_set('{}', '$.', '2')")]
    [Arguments("json_set('{}', '$.*', '2')")]
    [Arguments("json_set('{}', '$[', '2')")]
    [Arguments("json_set('{}', '$[x]', '2')")]
    [Arguments("json_set('{}', '$.\"x', '2')")]
    [Arguments("json_set('{}', '/~', '2')")]
    [Arguments("json_set('{}', '/~2', '2')")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Rejects argument counts.</summary>
    /// <param name="name">Operation.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("JSON_SET")]
    [Arguments("JSON_REMOVE")]
    public async Task Arity(string name) =>
        await Assert.That(() => SqlJsonEdit.Bind<int>(name, [])).Throws<FormatException>();

    /// <summary>Bounds editing path depth for both grammars.</summary>
    /// <param name="pointer">Whether using JSON Pointer.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Depth(bool pointer)
    {
        const int maximumDepth = 64;
        var prefix = pointer ? string.Empty : "$";
        var segment = pointer ? "/a" : ".a";
        var path = prefix + string.Concat(Enumerable.Repeat(segment, maximumDepth));
        var read = SqlJsonEdit.Bind<int>("JSON_REMOVE", [static _ => "{}", _ => path]);
        await Assert.That(read(0)).IsEqualTo("{}");
        var invalid = SqlJsonEdit.Bind<int>("JSON_SET", [static _ => "{}", _ => path + segment, static _ => "1"]);
        await Assert.That(() => invalid(0)).Throws<FormatException>();
    }

    /// <summary>Reports declared JSON even when the document is SQL null.</summary>
    /// <returns>Query verification.</returns>
    [Test]
    public async Task InspectEditedDocuments()
    {
        const string sql = "SELECT typeof(json_set('{}', '$.k', '1')), pg_typeof(json_remove(NULL, '$.k'))";
        await GroupingAssertions.CheckAsync(sql, [["JSON", "json"]]);
    }
}
