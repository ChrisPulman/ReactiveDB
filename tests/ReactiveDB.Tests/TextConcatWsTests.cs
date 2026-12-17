// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks separator-based scalar concatenation.</summary>
public sealed class TextConcatWsTests
{
    /// <summary>Checks arity, nulls, empty strings, and scalar conversion.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task JoinValues()
    {
        await GroupingAssertions.CheckAsync("SELECT concat_ws(',', 'a', NULL, 'b'), concat_ws(',', NULL, NULL), concat_ws(',', '', ''), concat_ws(NULL, 'a', 'b')", [["a,b", string.Empty, ",", null]]);
        await GroupingAssertions.CheckAsync("SELECT concat_ws('-', 'one'), concat_ws('', 'a', 'b'), concat_ws(7, 12, true, false, DATE '2024-01-02')", [["one", "ab", "127true7false72024-01-02"]]);
        await GroupingAssertions.CheckAsync("SELECT concat_ws(s, a, b) FROM (VALUES (',', 'x', NULL), (NULL, 'x', 'y'), ('-', '', 'z')) t(s,a,b)", [["x"], [null], ["-z"]]);
    }

    /// <summary>Rejects calls without a value to join.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidArity()
    {
        foreach (var sql in new[] { "SELECT concat_ws()", "SELECT concat_ws(',')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
