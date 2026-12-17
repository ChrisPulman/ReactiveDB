// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks regular expression row expansion.</summary>
public sealed class RegexRowsTests
{
    /// <summary>Splits strings and preserves empty fields and null inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Splits()
    {
        await GroupingAssertions.CheckAsync("SELECT regexp_split_to_table('hello world; 42',';? ') AS part", [["hello"], ["world"], ["42"]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_split_to_table(',a,,',',') AS part", [[string.Empty], ["a"], [string.Empty], [string.Empty]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_split_to_table('',',') AS part", [[string.Empty]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_split_to_table(NULL,',') AS part", []);
        await GroupingAssertions.CheckAsync("SELECT regexp_split_to_table('a',NULL) AS part", [["a"]]);
        await GroupingAssertions.CheckAsync("SELECT ReGeXp_SpLiT_To_TaBlE ('aXb','x','i') AS part", [["a"], ["b"]]);
    }

    /// <summary>Uses input columns, side by side expansion, and relational clauses.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Composition()
    {
        const int two = 2;
        const int three = 3;
        await GroupingAssertions.CheckAsync("SELECT id, regexp_split_to_table(value,',') AS part FROM (VALUES (1,'a,b'),(2,'c')) t(id,value)", [[1, "a"], [1, "b"], [two, "c"]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_split_to_table('b,a',',') AS part, unnest([1,2,3]) AS n", [["b", 1], ["a", two], [null, three]]);
        await GroupingAssertions.CheckAsync("SELECT part FROM (SELECT regexp_split_to_table('c,a,b',',') AS part) t WHERE part <> 'c' ORDER BY part DESC LIMIT 1", [["b"]]);
        await GroupingAssertions.CheckAsync("SELECT * FROM regexp_split_to_table('a,b',',') AS t(part)", [["a"], ["b"]]);
        await GroupingAssertions.CheckAsync("SELECT regexp_split_to_table(concat('a',',b'),',') AS first, regexp_split_to_table('x,y',',') AS second", [["a", "x"], ["b", "y"]]);
    }

    /// <summary>Rejects nested row expansions before rewriting overlapping calls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Nested()
    {
        const string sql = "SELECT regexp_split_to_table(regexp_split_to_table('a,b',','),'b')";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Leaves literal and identifier tokens unchanged.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task QuotedText()
    {
        await GroupingAssertions.CheckAsync("SELECT 'regexp_split_to_table(' AS text", [["regexp_split_to_table("]]);
        const string quoted = "SELECT 1 AS \"regexp_split_to_table(\"";
        await Assert.That(SqlRegexRows.Rewrite(quoted)).IsEqualTo(quoted);
        await GroupingAssertions.CheckAsync("SELECT 1", [[1]]);
    }
}
