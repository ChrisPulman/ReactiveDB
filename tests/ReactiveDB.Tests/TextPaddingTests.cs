// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Unicode padding and translation.</summary>
public sealed class TextPaddingTests
{
    /// <summary>Checks scalar lengths, pad cycles, truncation and translation rules.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Functions()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT translate('abcaba','ab','X'), replace('aaaa','aa','b'), lpad('ab',5,'xy')",
            [["XcXX", "bb", "xyxab"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT lpad('😀',3,'ab'), rpad('😀',3,'ab'), lpad('😀a',1,'x'), rpad('abc',0,''), "
            + "repeat('😀',2), repeat('a',-1), repeat('',3), translate('😀abc','😀ab','xy'), "
            + "translate('aaa','aa','xy'), translate('abc','',''), lpad('abc',2,''), rpad('a',1,'')",
            [["ab😀", "😀ab", "😀", string.Empty, "😀😀", string.Empty, string.Empty, "xyc", "xxx", "abc", "ab", "a"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT repeat([1,2],2)[3], length(repeat([],2147483647)), decode(repeat(encode('a'),2)), octet_length(repeat(encode(''),2147483647))",
            [[1, 0L, "aa", 0L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT lpad('x',4,'😀b'), rpad('z',2,'😀ba'), rpad('a',5,'xy'), repeat('',4294967296), repeat('a',-4294967296)",
            [["😀b😀x", "z😀", "axyxy", string.Empty, string.Empty]]);
        await GroupingAssertions.CheckAsync(
            "SELECT lpad(NULL,1,'x'), rpad('a',NULL,'x'), translate('a','a',NULL), repeat('a',NULL)",
            [[null, null, null, null]]);
    }

    /// <summary>Rejects invalid argument counts and empty expansion padding.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT repeat('a')", "SELECT lpad('a',2)", "SELECT translate('a','b')", "SELECT lpad('a',2,'')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
