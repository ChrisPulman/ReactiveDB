// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks first capture projection.</summary>
public sealed class RegexExtractTests
{
    /// <summary>Checks scalar and named capture results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Captures()
    {
        await GroupingAssertions.CheckAsync("SELECT regexp_extract('abc', '(a)(b)', 2)", [["b"]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_extract('zzz', '(a)')", [[string.Empty]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_extract('ABC', '(a)', 1, 'i')", [["A"]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_extract(NULL, '(a)')", [[null]]);
        await GroupingAssertions.CheckAsync("SELECT struct_extract(regexp_extract('ab', '(a)(b)', ['first','second']), 'second')", [["b"]]);
    }

    /// <summary>Checks invalid arguments and missing optional groups.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Boundaries()
    {
        await GroupingAssertions.CheckAsync("SELECT regexp_extract('a',NULL), regexp_extract('a','a',NULL), regexp_extract('a','a',0,NULL)", [[null, null, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_extract('a','a'), regexp_extract('a','a',1), regexp_extract('b','(a)?b',1), regexp_extract('A','a',0,'ic')",
            [["a", string.Empty, string.Empty, string.Empty]]);
        await GroupingAssertions.CheckAsync("SELECT struct_extract(regexp_extract('z','(a)', ['x']), 'x')", [[string.Empty]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_extract('a','a','0')", [["a"]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_extract('a.b','a.b',0,'l')", [["a.b"]]);
        await GroupingAssertions.CheckAsync("SELECT struct_extract(regexp_extract('b','(a)?b', ['x']), 'x')", [[string.Empty]]);
        foreach (var sql in new[]
        {
            "SELECT regexp_extract('a')",
            "SELECT regexp_extract('a','a',0,'',0)",
            "SELECT regexp_extract('a','a',-1)",
            "SELECT regexp_extract('a','a',10)",
            "SELECT regexp_extract('a','a',0,'z')",
            "SELECT regexp_extract('a','a',['x'])",
            "SELECT regexp_extract('a','(a)',[''])",
            "SELECT regexp_extract('ab','(a)(b)',['x','X'])",
            "SELECT regexp_extract('a','(a)',[1])",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
