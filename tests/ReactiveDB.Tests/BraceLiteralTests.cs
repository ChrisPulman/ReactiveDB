// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested SQL record and map literals.</summary>
public sealed class BraceLiteralTests
{
    /// <summary>Second input value.</summary>
    private const int Second = 2;

    /// <summary>Third input value.</summary>
    private const int Third = 3;

    /// <summary>Checks names, nested lists and map values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Nested()
    {
        const string sql = "SELECT struct_extract({'a''b': 1}, 'a''b'), struct_extract({\"a,b\": 2}, 'a,b'), "
            + "struct_extract({item: MAP {'k': [3,4]}}, 'item')['k'][1], cardinality(MAP {}), MAP {1: 'first', 2: NULL}[2]";
        await GroupingAssertions.CheckAsync(sql, [[1, Second, Third, 0L, null]]);
    }

    /// <summary>Evaluates key and value expressions for each row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Rows()
    {
        const string sql = "SELECT struct_extract(MAP {i + 1: {x: i, y: NULL}}[i + 1], 'x') FROM (VALUES (1),(2)) v(i)";
        await GroupingAssertions.CheckAsync(sql, [[1], [Second]]);
        await GroupingAssertions.CheckAsync("SELECT struct_extract(s, 'b') FROM (VALUES ({a: 1, b: 2})) v(s)", [[Second]]);
    }

    /// <summary>Rejects malformed literals and duplicate entries.</summary>
    /// <param name="expression">Invalid SQL expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{a: 1, 'A': 2}")]
    [Arguments("{}")]
    [Arguments("{a 1}")]
    [Arguments("MAP {NULL: 1}")]
    [Arguments("MAP {'x': 1, 'x': 2}")]
    [Arguments("MAP {1: 2")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
