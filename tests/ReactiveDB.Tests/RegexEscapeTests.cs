// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks regular-expression literal quoting.</summary>
public sealed class RegexEscapeTests
{
    /// <summary>Escapes punctuation while preserving letters and Unicode.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Escape()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_escape('https://example.org'), regexp_escape('a_b 42!'), regexp_escape('é😀'), regexp_escape(''), regexp_escape(NULL)",
            [[@"https\:\/\/example\.org", @"a_b\ 42\!", "é😀", string.Empty, null]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_escape('\0' || '1')", [[@"\x001"]]);
    }

    /// <summary>Checks argument counts.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidArity()
    {
        foreach (var sql in new[] { "SELECT regexp_escape()", "SELECT regexp_escape('a','b')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
