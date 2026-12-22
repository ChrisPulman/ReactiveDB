// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Ensures unsupported pattern predicates retain scalar evaluation.</summary>
public sealed class SqlVectorizedPatternFallbackTests
{
    /// <summary>Rejects malformed or unsupported pattern predicate shapes.</summary>
    /// <param name="sql">The predicate text to parse.</param>
    /// <param name="textColumn">Whether the resolved column stores text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("name LIKE", true)]
    [Arguments("name NOT LIKE", true)]
    [Arguments("name LIKE other", true)]
    [Arguments("name LIKE 123", true)]
    [Arguments("name LIKE NULL", true)]
    [Arguments("name LIKE 'a%' extra", true)]
    [Arguments("name LIKE ('a%')", true)]
    [Arguments("missing LIKE 'a%'", true)]
    [Arguments("123 LIKE 'a%'", true)]
    [Arguments("name LIKE 'a%'", false)]
    [Arguments("name NOT LIKE 'a%'", false)]
    [Arguments("name LIKE 'a%' ESCAPE", true)]
    [Arguments("name LIKE 'a%' ESCAPE other", true)]
    [Arguments("name IS DISTINCT other", true)]
    [Arguments("name IS DISTINCT FROM other", true)]
    [Arguments("name LIKE 'a%' ESCAPE 'xy'", true)]
    [Arguments("name LIKE 'a!' ESCAPE '!'", true)]
    [Arguments("name LIKE 'a%' ESCAPE '!' ESCAPE '#'", true)]
    [Arguments("name SIMILAR 'a%'", true)]
    [Arguments("name SIMILAR FROM 'a%'", true)]
    [Arguments("name SIMILAR TO", true)]
    [Arguments("name SIMILAR TO 'a' OR name IS NULL", true)]
    [Arguments("name IS NULL AND name SIMILAR TO 'b'", true)]
    [Arguments("name SIMILAR TO other", true)]
    [Arguments("name SIMILAR TO 'a%' ESCAPE other", true)]
    [Arguments("name SIMILAR TO 'a%'", false)]
    [Arguments("name LIKE 'a%' AND missing LIKE 'b%'", true)]
    [Arguments("name LIKE 'a%' OR missing LIKE 'b%'", true)]
    public async Task Parse_UnsupportedPattern_ReturnsNull(string sql, bool textColumn)
    {
        var predicate = SqlVectorizedPredicate.Parse(
            sql,
            static name => name == "name" ? 0 : -1,
            out _,
            textColumn: _ => textColumn);

        await Assert.That(predicate).IsNull();
    }
}
