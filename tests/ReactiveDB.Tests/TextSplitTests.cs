// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks delimiter splitting.</summary>
public sealed class TextSplitTests
{
    /// <summary>Checks fields, aliases and Unicode.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Fields()
    {
        await GroupingAssertions.CheckAsync("SELECT string_split_regex('a', NULL), string_split('a', NULL)", [[null, null]]);
        foreach (var name in new[] { "string_split", "str_split", "string_to_array", "split" })
        {
            await GroupingAssertions.CheckAsync($"SELECT {name}('a--b--','--')[2], {name}('😀x','')[1], {name}(NULL,',')", [["b", "😀", null]]);
            await GroupingAssertions.CheckAsync($"SELECT {name}('abc',NULL)[1], list_count({name}('',''))", [[null, 0]]);
        }

        await GroupingAssertions.CheckAsync("SELECT split_part('a,b',',',-1), split_part('a,b',',',1), split_part('a,b',',',3), split_part('a',',',-3)", [["b", "a", string.Empty, string.Empty]]);
        await GroupingAssertions.CheckAsync("SELECT split_part('aaa','aa',-1)", [["a"]]);
        await GroupingAssertions.CheckAsync("SELECT split_part('😀x','',1), split_part('😀x','',-1), split_part('x','',2)", [["😀", "x", string.Empty]]);
        await GroupingAssertions.CheckAsync("SELECT split_part(NULL,',',1), split_part('a',NULL,1), split_part('a',',',NULL)", [[null, null, null]]);
    }

    /// <summary>Stores the result in a table with an inferred list type.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StoredFields()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE parts AS SELECT string_split('one,,three',',') AS words", CancellationToken.None);
        var row = await db.Current.QuerySql("SELECT words[2] AS middle, words[3] AS tail FROM parts", CancellationToken.None).SingleAsync();
        await Assert.That(row["middle"]).IsEqualTo(string.Empty);
        await Assert.That(row["tail"]).IsEqualTo("three");
    }

    /// <summary>Rejects invalid arguments.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT string_split('a')", "SELECT split_part('a',',')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
