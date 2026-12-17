// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded replacement behavior.</summary>
public sealed class RegexReplaceTests
{
    /// <summary>Checks first, global, captures, options and nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Replace()
    {
        await GroupingAssertions.CheckAsync("SELECT regexp_replace('abc','(b|c)','X'), regexp_replace('abc','(b|c)','X','g'), regexp_replace('abc','(a)(b)','\\2\\1')", [["aXc", "aXX", "bac"]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_replace('AbA','a','x','gi'), regexp_replace('AbA','a','x','ic'), regexp_replace('a.b','.','x','l')", [["xbx", "AbA", "axb"]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_replace('😀x','','-','g'), regexp_replace('abc','z','x'), regexp_replace('abc','abc','\\0')", [["-😀-x-", "abc", "abc"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_replace(NULL,'a','b'), regexp_replace('a',NULL,'b'), regexp_replace('a','a',NULL), regexp_replace('a','a','b',NULL)",
            [[null, null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_replace('a','a','\\\\'), regexp_replace('ab','(a)(z)?','\\2')", [["\\", "b"]]);
    }

    /// <summary>Rejects malformed inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT regexp_replace('a')",
            "SELECT regexp_replace('a','a','b','g','c')",
            "SELECT regexp_replace('a','a','b','x')",
            "SELECT regexp_replace('a','a','b','a')",
            "SELECT regexp_replace('a','[','b')",
            "SELECT regexp_replace('a','a','\\')",
            "SELECT regexp_replace('a','a','\\9')",
            "SELECT regexp_replace('a','a','\\x')",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
