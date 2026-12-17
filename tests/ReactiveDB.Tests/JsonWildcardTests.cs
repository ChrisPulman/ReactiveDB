// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Wildcard extraction and ordered path-list behavior.</summary>
public sealed class JsonWildcardTests
{
    /// <summary>Checks ordered wildcard results.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Comma separated expected values.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("""json_extract('{"a":[1,2,null]}', '$.a[*]')""", "1,2,null")]
    [Arguments("""json_extract_string('["a","b",null]', '$[*]')""", "a,b,")]
    [Arguments("""json_extract('{"a":{"x":1,"y":2}}', '$.a.*')""", "1,2")]
    [Arguments("""json_extract('{"a":[{"x":[1,2]},{"x":[3]},{},null]}', '$.a[*].x[*]')""", "1,2,3")]
    [Arguments("""json_extract('{"a":{"x":{"n":1},"y":{"n":2},"z":{}}}', '$.a.*.n')""", "1,2")]
    [Arguments("""json_extract('{"a":[{"x":1},{"y":2}]}', '$.a[*].*')""", "1,2")]
    [Arguments("""json_extract('{"a.b":[1,2]}', '$."a.b"[*]')""", "1,2")]
    [Arguments("""json_extract('{"*":[1,2]}', '$."*"[*]')""", "1,2")]
    [Arguments("""json_extract('{"a":[1]}', '$.missing[*]')""", "")]
    [Arguments("""json_extract('{"a":1}', '$.a[*]')""", "")]
    [Arguments("json_extract('[1]', '$.*')", "")]
    [Arguments("json_extract('[]', '$[*]')", "")]
    [Arguments("json_exists('[null,1]', '$[*]')", "True,True")]
    [Arguments("json_value('[1,{},null]', '$[*]')", "1,,")]
    [Arguments("""json_extract_path_text('{"a":[true]}', '$.a[*]')""", "true")]
    [Arguments("json_extract('[[1,2],[3]]', '$[*][#-1]')", "2,3")]
    public async Task Extract(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(string.Join(",", (object?[])row["result"]!)).IsEqualTo(expected);
    }

    /// <summary>Preserves literal stars, list nesting and key enumeration.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PathLists()
    {
        var row = await new Database().Current.QuerySql(
            """SELECT json_extract('{"*":4,"a":[1,2]}', ['/a/*', '$."*"', '$.a[*]', NULL]) AS items, """
            + """json_keys('{"a":[{"x":1},{"y":2}]}', '$.a[*]') AS keys, """
            + """json_keys('{"a":[{"x":1}]}', ['$.a[*]', '$.none']) AS lists""",
            CancellationToken.None).SingleAsync();
        var items = (object?[])row["items"]!;
        await Assert.That(items[0]).IsNull();
        await Assert.That(items[1]).IsEqualTo("4");
        await Assert.That(string.Join(",", (object?[])items[2]!)).IsEqualTo("1,2");
        await Assert.That(items[3]).IsNull();
        var keys = (object?[])row["keys"]!;
        await Assert.That(string.Join(",", (object?[])keys[0]!)).IsEqualTo("x");
        await Assert.That(string.Join(",", (object?[])keys[1]!)).IsEqualTo("y");
        var lists = (object?[])row["lists"]!;
        await Assert.That(string.Join(",", (object?[])((object?[])lists[0]!)[0]!)).IsEqualTo("x");
        await Assert.That(lists[1]).IsNull();
    }
}
