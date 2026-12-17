// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks regular-expression splitting and aliases.</summary>
public sealed class RegexSplitTests
{
    /// <summary>Exercises matches, empty matches, flags, and nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Split()
    {
        foreach (var name in new[] { "string_split_regex", "str_split_regex", "regexp_split_to_array" })
        {
            await GroupingAssertions.CheckAsync($"SELECT {name}('hello world; 42',';? ')[2], {name}('a1a11a','[0-9]+')[3], {name}('a,b,',',')[3]", [["world", "a", string.Empty]]);
            await GroupingAssertions.CheckAsync($"SELECT {name}('','')[1]", [[string.Empty]]);
            await GroupingAssertions.CheckAsync($"SELECT {name}('😀x','')[1], {name}('abc','(|abc)')[2], {name}('AbA','a','i')[2]", [["😀", "b", "b"]]);
            await GroupingAssertions.CheckAsync($"SELECT {name}(NULL,','), {name}('abc',NULL)[1], {name}('a',',',NULL)", [[null, "abc", null]]);
            await GroupingAssertions.CheckAsync($"SELECT {name}('a.b','.','l')[2], {name}('abc','z')[1], {name}('','z')[1]", [["b", "abc", string.Empty]]);
            await GroupingAssertions.CheckAsync($"SELECT {name}('AbA','a','ic')[1], {name}('a,b',',')[2], {name}('abc','abc')[2]", [["AbA", "b", string.Empty]]);
        }
    }

    /// <summary>Evaluates changing row values and defers unused literals.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RowValues()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT string_split_regex(v,p)[2] FROM (VALUES ('a,b',','),('c.d','[.]')) t(v,p)",
            [["b"], ["d"]]);
        await GroupingAssertions.CheckAsync("SELECT IF(false, string_split_regex('x','[')[1], 'unused')", [["unused"]]);
    }

    /// <summary>Rejects invalid patterns, flags, and argument counts.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT string_split_regex('a')", "SELECT string_split_regex('a','b','c','d')", "SELECT string_split_regex('a','[')", "SELECT string_split_regex('a','a','x')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
