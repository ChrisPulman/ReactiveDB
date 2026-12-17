// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON formatting behavior.</summary>
public sealed class JsonCompactTests
{
    /// <summary>Formats nested values and propagates null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Formats()
    {
        await GroupingAssertions.CheckAsync("SELECT json('[1.50,1e2,18446744073709551615]'), json_pretty('1.50')", [["[1.5,100.0,18446744073709551615]", "1.5"]]);
        await GroupingAssertions.CheckAsync("SELECT json('1e99')", [["1e+99"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT json(' { \"a\" : [ 1, true, null ] } '), json_pretty('{\"a\":[1,true,null]}'), json(NULL), json_pretty(NULL), json('42'), json_pretty('[]')",
            [["{\"a\":[1,true,null]}", "{\n    \"a\": [\n        1,\n        true,\n        null\n    ]\n}", null, null, "42", "[]"]]);
    }

    /// <summary>Rejects invalid documents and argument counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidInputs()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[] { "SELECT json()", "SELECT json('{}','[]')", "SELECT json('bad')", "SELECT json_pretty('bad')", "SELECT json('1e9999')" })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
