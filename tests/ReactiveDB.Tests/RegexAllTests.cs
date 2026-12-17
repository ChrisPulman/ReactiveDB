// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extraction lists.</summary>
public sealed class RegexAllTests
{
    /// <summary>Two matches.</summary>
    private const long Two = 2L;

    /// <summary>Checks captures, flags and empty results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Extracts() =>
        GroupingAssertions.CheckAsync(
            "SELECT len(regexp_extract_all('a1 b22','[0-9]+')), regexp_extract_all(NULL,'x'), "
            + "len(regexp_extract_all('abc','z')), len(regexp_extract_all('Aa','a',0,'i'))",
            [[Two, null, 0L, Two]]);

    /// <summary>Checks option ordering, groups, zero length and invalid calls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EdgeCases()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT len(regexp_extract_all('Aa','a',0,'ic')), len(regexp_extract_all('aba','a')), len(regexp_extract_all('a','')), "
            + "len(regexp_extract_all('a1 b2','([a-z])([0-9])',2)), len(regexp_extract_all('b','(a)?b',1))",
            [[1L, Two, Two, Two, 1L]]);
        foreach (var sql in new[]
        {
            "SELECT regexp_extract_all('a')",
            "SELECT regexp_extract_all('a','a',0,'',0)",
            "SELECT regexp_extract_all('a','a',-1)",
            "SELECT regexp_extract_all('a','a',10)",
            "SELECT regexp_extract_all('a','a',1)",
            "SELECT regexp_extract_all('a','a',0,'z')",
            "SELECT regexp_extract_all('a','[')",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Checks null operands and persistence of repeated captures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoredCaptures()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_extract_all('a',NULL), regexp_extract_all('a','a',NULL), regexp_extract_all('a','a',0,NULL)",
            [[null, null, null]]);
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE matches AS SELECT regexp_extract_all('a2b3','([0-9])',1) AS parts FROM range(2) t(i)", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT parts[2] AS part FROM matches", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo((int)Two);
        await Assert.That(rows[1]["part"]).IsEqualTo((object)"3");
    }

    /// <summary>Checks literal anchors and bounded input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Anchors()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT len(regexp_extract_all('aa','^a')), len(regexp_extract_all('bb','^a')), "
            + "len(regexp_extract_all('aa','a$')), len(regexp_extract_all('bb','a$'))",
            [[1L, 0L, 1L, 0L]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT regexp_extract_all(repeat('a',4097),'a')", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
