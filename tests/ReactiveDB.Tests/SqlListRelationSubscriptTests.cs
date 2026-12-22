// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list subscripts used as a standalone relation.</summary>
public sealed class SqlListRelationSubscriptTests
{
    /// <summary>The first position in a list or relation.</summary>
    private const long First = 1L;

    /// <summary>The second position in a list or relation.</summary>
    private const long Second = 2L;

    /// <summary>The third position in a list or relation.</summary>
    private const long Third = 3L;

    /// <summary>Resolves the default column and a fully qualified alias.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultAndAliasedColumns()
    {
        await GroupingAssertions.CheckAsync("SELECT generate_subscripts FROM generate_subscripts([10, NULL, 30], 1) ORDER BY generate_subscripts", [[First], [Second], [Third]]);
        await GroupingAssertions.CheckAsync("SELECT s.position FROM generate_subscripts([10, 20], 1) AS s(position) ORDER BY s.position DESC", [[Second], [First]]);
    }

    /// <summary>Checks the default and renamed ordinality columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Ordinality()
    {
        await GroupingAssertions.CheckAsync("SELECT generate_subscripts, ordinality FROM generate_subscripts([10, 20], 1) WITH ORDINALITY ORDER BY ordinality", [[First, First], [Second, Second]]);
        await GroupingAssertions.CheckAsync(
            "SELECT s.position, s.ordinal FROM generate_subscripts([10, 20, 30], 1) WITH ORDINALITY AS s(position, ordinal) ORDER BY s.ordinal DESC",
            [[Third, Third], [Second, Second], [First, First]]);
    }

    /// <summary>Empty and null lists produce no rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNullLists()
    {
        await GroupingAssertions.CheckAsync("SELECT * FROM generate_subscripts([], 1)", []);
        await GroupingAssertions.CheckAsync("SELECT * FROM generate_subscripts(NULL, 1) WITH ORDINALITY", []);
    }

    /// <summary>Rejects missing, unsupported and malformed dimensions.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM generate_subscripts([1])")]
    [Arguments("SELECT * FROM generate_subscripts([1], 0)")]
    [Arguments("SELECT * FROM generate_subscripts([1], 2)")]
    [Arguments("SELECT * FROM generate_subscripts([1], NULL)")]
    [Arguments("SELECT * FROM generate_subscripts([1], 'no')")]
    [Arguments("SELECT * FROM generate_subscripts([1], 1, 1)")]
    public async Task InvalidDimension(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
