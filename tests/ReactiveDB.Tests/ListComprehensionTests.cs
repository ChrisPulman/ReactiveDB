// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list comprehension expressions through SQL queries.</summary>
public sealed class ListComprehensionTests
{
    /// <summary>Expected second position.</summary>
    private const int Two = 2;

    /// <summary>Expected incremented value.</summary>
    private const int Three = 3;

    /// <summary>Expected doubled value.</summary>
    private const int Four = 4;

    /// <summary>Expected captured value.</summary>
    private const int Five = 5;

    /// <summary>Projects elements and filters before projecting while retaining original positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task ProjectionAndFilter()
    {
        const string sql = "SELECT [x + 1 FOR x IN [1,2,3]][2], "
            + "[x * 2 FOR x IN [1,2,3] IF x > 1][1], "
            + "[i FOR x,i IN [10,20,30] IF x > 10][1], "
            + "[x + i FOR x,i IN [1,2]][2]";
        return GroupingAssertions.CheckAsync(sql, [[Three, Four, Two, Four]]);
    }

    /// <summary>Captures row columns and outer locals, and permits inner scopes to shadow locals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task CaptureAndShadowing()
    {
        const string sql = "SELECT [x + delta FOR x IN items IF x > 1][1], "
            + "[[x + y FOR y IN [3]] FOR x IN [1,2]][2][1], "
            + "[[x FOR x IN [5]] FOR x IN [1]][1][1], "
            + "[x FOR x IN items][1] FROM (VALUES ([1,2], 3, 99)) t(items, delta, x)";
        return GroupingAssertions.CheckAsync(sql, [[Five, Five, Five, 1]]);
    }

    /// <summary>Preserves null values and treats unknown predicates as false.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task NullAndEmpty()
    {
        const string sql = "SELECT list_count([x FOR x IN []]), [x FOR x IN NULL], "
            + "[x FOR x IN [1,NULL,3]][2], list_count([x FOR x IN [1,NULL,3] IF x > 1]), "
            + "list_count([x FOR x IN [1,2] IF NULL])";
        return GroupingAssertions.CheckAsync(sql, [[0, null, null, 1, 0]]);
    }

    /// <summary>Recognizes keywords only outside quoted strings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task QuotedKeywords()
    {
        const string sql = "SELECT ['FOR IF' FOR x IN [1]][1], "
            + "[x FOR x IN ['FOR','IF'] IF x = 'IF'][1], ['it''s FOR IF' FOR x IN [1]][1]";
        return GroupingAssertions.CheckAsync(sql, [["FOR IF", "IF", "it's FOR IF"]]);
    }

    /// <summary>Does not evaluate projections for rejected elements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task LazyProjection()
    {
        const string sql = "SELECT [CAST(x AS INTEGER) FOR x IN ['bad','2'] IF x = '2'][1], "
            + "list_count([CAST(x AS INTEGER) FOR x IN ['bad'] IF false])";
        return GroupingAssertions.CheckAsync(sql, [[Two, 0]]);
    }

    /// <summary>Checks nested function commas, lowercase tokens and nested input lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task NestedInput()
    {
        const string sql = "SELECT [coalesce(x, 0) for x in [v for v in [null,2,3] if v is null or v > 2]][2], "
            + "[x for x in [1,2] if (x > 0 and x < 2)][1], ['FOR'][1], [1,'for'][1]";
        return GroupingAssertions.CheckAsync(sql, [[Three, 1, "FOR", 1]]);
    }

    /// <summary>Leaves standalone identifiers, quoted text and unfinished nested expressions to the ordinary parser.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrdinaryLists()
    {
        const int afterQuotedName = 7;
        await Assert.That(SqlComprehension.Find("for]")).IsEqualTo(-1);
        await Assert.That(SqlComprehension.Find("'for'")).IsEqualTo(-1);
        await Assert.That(SqlComprehension.Find("\"a FOR b\"]")).IsEqualTo(-1);
        await Assert.That(SqlComprehension.Find("\"a, b\" FOR x IN [1]]")).IsEqualTo(afterQuotedName);
        await Assert.That(SqlComprehension.Find("\"a\"\" FOR b\"]")).IsEqualTo(-1);
        await Assert.That(SqlComprehension.Find("concat('for', 'x')]")).IsEqualTo(-1);
    }

    /// <summary>Rejects malformed syntax, duplicate names and non-Boolean predicates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[]
        {
            "SELECT [x FOR IN [1]]",
            "SELECT [x FOR x [1]]",
            "SELECT [x FOR x IN]",
            "SELECT [x FOR x IN [1] IF]",
            "SELECT [x FOR x,x IN [1]]",
            "SELECT [x FOR x,X IN [1]]",
            "SELECT [x FOR x,i,j IN [1]]",
            "SELECT [x FOR x IN [1] IF x]",
        })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
