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

    /// <summary>Checks hex literals and escaped null delimiters.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task HexLiterals()
    {
        await GroupingAssertions.CheckAsync("SELECT string_split_regex('a\0b',regexp_escape('\0'))[2]", [["b"]]);
        await GroupingAssertions.CheckAsync(@"SELECT regexp_matches('d','\x64'), regexp_matches('w','[\x77]'), regexp_matches('A','[\x41-\x5a]')", [[true, true, true]]);
        foreach (var sql in new[] { @"SELECT regexp_matches('a','\x0')", @"SELECT regexp_matches('a','\xGG')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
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
