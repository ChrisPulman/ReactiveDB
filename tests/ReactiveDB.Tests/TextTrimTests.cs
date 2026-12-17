// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Unicode text trimming.</summary>
public sealed class TextTrimTests
{
    /// <summary>Trims requested edges and sets of scalar values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TrimsEdges()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT ltrim('😀😀abc😀','😀'), rtrim('😀abc😀😀','😀'), trim('😀x😀','😀'), trim('abXba','ab'), trim(' x ',''), ltrim('', 'x'), rtrim('xxx','x')",
            [["abc😀", "😀abc", "x", "X", " x ", string.Empty, string.Empty]]);
        await GroupingAssertions.CheckAsync(
            "SELECT trim('  x  '), ltrim('  x '), rtrim(' x  '), trim('\t x \n'), ltrim('abc','x'), rtrim('abc','x')",
            [["x", "x ", " x", "\t x \n", "abc", "abc"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT ltrim(NULL), rtrim('a',NULL), trim(NULL,'x'), trim('x',NULL)",
            [[null, null, null, null]]);
    }

    /// <summary>Rejects incorrect argument counts.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidArity()
    {
        foreach (var sql in new[] { "SELECT ltrim()", "SELECT rtrim('a','b','c')", "SELECT trim()" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
