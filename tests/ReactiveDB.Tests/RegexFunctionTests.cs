// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded SQL regex matching.</summary>
public sealed class RegexFunctionTests
{
    /// <summary>Checks search, full match, alternatives and literal flags.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Matches()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_matches('abc123','[0-9]+'), regexp_full_match('abc123','[0-9]+'), "
            + "regexp_full_match('abc123','[a-z]+[0-9]+'), regexp_matches('b','a|b','c'), "
            + "regexp_matches('a.b','.','l'), regexp_full_match('a.b','a.b','cl'), "
            + "regexp_matches('abc','z','l'), regexp_full_match('abc','a','l')",
            [[true, false, true, true, true, true, false, false]]);
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_full_match('ABC','[a-z]+','i'), regexp_matches('abc','[A-Z]+','i'), "
            + "regexp_matches('ABC','abc','ic'), regexp_matches('ABC','abc','ci'), "
            + "regexp_matches('ABC','abc','il'), regexp_full_match('ABC','abc','il')",
            [[true, true, false, true, true, true]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_matches('0','[a-z]','i'), regexp_matches('z','[A-Z]','i')", [[false, true]]);
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_matches(NULL,'x'), regexp_matches('x',NULL), regexp_matches('x','x',NULL)",
            [[null, null, null]]);
    }

    /// <summary>Checks reuse across rows and changes to either cache key.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MatchesChangingPatterns() =>
        GroupingAssertions.CheckAsync(
            "SELECT regexp_matches(v,p,f) AS hit FROM (VALUES ('A','a','c'),('a','a','c'),('A','a','i'),('B','b','i')) t(v,p,f)",
            [[false], [true], [true], [true]]);

    /// <summary>Rejects invalid patterns, options and signatures.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT regexp_matches('x')",
            "SELECT regexp_full_match('x','x','','')",
            "SELECT regexp_matches('x','[')",
            "SELECT regexp_matches('x','x','z')",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
