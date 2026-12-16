// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises modifiers on wildcard projections.</summary>
public sealed class StarModifierTests
{
    /// <summary>The number two.</summary>
    private const int Two = 2;

    /// <summary>The number three.</summary>
    private const int Three = 3;

    /// <summary>The number four.</summary>
    private const int Four = 4;

    /// <summary>Excludes one column or a list of columns in source order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcludeSingleAndList()
    {
        const string single = "SELECT * EXCLUDE b FROM (VALUES (1, 2, 3, 4)) t(a, b, c, d)";
        object?[][] singleExpected = [[1, Three, Four]];
        await GroupingAssertions.CheckAsync(single, singleExpected);

        const string list = "SELECT * EXCLUDE (b, d) FROM (VALUES (1, 2, 3, 4)) t(a, b, c, d)";
        object?[][] listExpected = [[1, Three]];
        await GroupingAssertions.CheckAsync(list, listExpected);
    }

    /// <summary>Accepts EXCEPT as a synonym for EXCLUDE.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExceptExcludesColumns()
    {
        const string sql = "SELECT * EXCEPT (a, c) FROM (VALUES (1, 2, 3)) t(a, b, c)";
        object?[][] expected = [[Two]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Replaces a column without changing its position.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplaceExpression()
    {
        const string sql = "SELECT * REPLACE (a + 1 AS a) FROM (VALUES (1, 2, 3)) t(a, b, c)";
        object?[][] expected = [[Two, Two, Three]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Renames a column while preserving its value and position.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RenameColumn()
    {
        const string sql = "SELECT * RENAME (b AS renamed) FROM (VALUES (1, 2, 3)) t(a, b, c)";
        object?[][] expected = [[1, Two, Three]];
        await GroupingAssertions.CheckAsync(sql, expected);
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["renamed"]).IsEqualTo(Two);
    }

    /// <summary>Applies a qualified wildcard modifier to its join operand.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QualifiedWildcardInJoin()
    {
        const string sql = "SELECT l.* EXCLUDE (id), r.label FROM (VALUES (1, 2, 3)) l(id, a, b) "
            + "JOIN (VALUES (1, 4)) r(key, label) ON l.id = r.key";
        object?[][] expected = [[Two, Three, Four]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Filters column names using case-sensitive and case-insensitive patterns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LikeAndIlikeFilterColumns()
    {
        const string like = "SELECT * LIKE 'a%' FROM (VALUES (1, 2, 3)) t(alpha, ALTO, beta)";
        object?[][] likeExpected = [[1]];
        await GroupingAssertions.CheckAsync(like, likeExpected);

        const string ilike = "SELECT * ILIKE 'a%' FROM (VALUES (1, 2, 3)) t(alpha, ALTO, beta)";
        object?[][] ilikeExpected = [[1, Two]];
        await GroupingAssertions.CheckAsync(ilike, ilikeExpected);
    }

    /// <summary>Combines exclusion, replacement and renaming in one wildcard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChainedModifiers()
    {
        const string sql = "SELECT * EXCLUDE (c) REPLACE (a + 1 AS a) RENAME (b AS renamed) "
            + "FROM (VALUES (1, 2, 3)) t(a, b, c)";
        object?[][] expected = [[Two, Two]];
        await GroupingAssertions.CheckAsync(sql, expected);
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["renamed"]).IsEqualTo(Two);
    }
}
