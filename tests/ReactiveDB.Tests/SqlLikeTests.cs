// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL LIKE and ILIKE predicates over derived values.</summary>
public sealed class SqlLikeTests
{
    /// <summary>The count when no rows match.</summary>
    private const int NoRows = 0;

    /// <summary>The number of rows in each single-row input.</summary>
    private const int OneRow = 1;

    /// <summary>The count when two rows match.</summary>
    private const int TwoRows = 2;

    /// <summary>Checks whole-string matching, wildcards, case sensitivity, and Unicode scalar matching.</summary>
    /// <param name="value">SQL literal for the input text.</param>
    /// <param name="predicate">The SQL predicate to evaluate.</param>
    /// <param name="matches">Whether the row should pass the filter.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("'abc'", "value LIKE 'abc'", true)]
    [Arguments("'xabc'", "value LIKE 'abc'", false)]
    [Arguments("'abcx'", "value LIKE 'abc'", false)]
    [Arguments("''", "value LIKE ''", true)]
    [Arguments("'a'", "value LIKE ''", false)]
    [Arguments("''", "value LIKE '%'", true)]
    [Arguments("''", "value LIKE '_'", false)]
    [Arguments("'abc'", "value LIKE 'a%c'", true)]
    [Arguments("'ac'", "value LIKE 'a%c'", true)]
    [Arguments("'abc'", "value LIKE 'a_c'", true)]
    [Arguments("'ac'", "value LIKE 'a_c'", false)]
    [Arguments("'😀'", "value LIKE '_'", true)]
    [Arguments("'😀x'", "value LIKE '_'", false)]
    [Arguments("'AbC'", "value LIKE 'a%c'", false)]
    [Arguments("'AbC'", "value ILIKE 'a%c'", true)]
    [Arguments("'AbC'", "value NOT ILIKE 'a%c'", false)]
    [Arguments("'AbC'", "value NOT LIKE 'a%c'", true)]
    [Arguments("'abc'", "value NOT LIKE 'a%c'", false)]
    [Arguments("'a.c'", "value LIKE 'a.c'", true)]
    [Arguments("'abc'", "value LIKE 'a.c'", false)]
    [Arguments("NULL", "value LIKE '%'", false)]
    [Arguments("NULL", "value NOT LIKE '%'", false)]
    [Arguments("'abc'", "value LIKE NULL", false)]
    [Arguments("'abc'", "value NOT ILIKE NULL", false)]
    [Arguments("'abc'", "value LIKE 'a%' ESCAPE ''", true)]
    [Arguments("'abc'", "value NOT LIKE 'a%' ESCAPE NULL", false)]
    [Arguments("'abc'", "value LIKE '%abcd'", false)]
    [Arguments("'a%c'", "value LIKE 'a!%c' ESCAPE '!'", true)]
    [Arguments("'abc'", "value LIKE 'a!%c' ESCAPE '!'", false)]
    [Arguments("'a_c'", "value LIKE 'a!_c' ESCAPE '!'", true)]
    [Arguments("'a!c'", "value LIKE 'a!!c' ESCAPE '!'", true)]
    [Arguments("'A%C'", "value ILIKE 'a!%c' ESCAPE '!'", true)]
    [Arguments("'a%c'", "value NOT LIKE 'a!%c' ESCAPE '!'", false)]
    public async Task LikeFiltersRows(string value, string predicate, bool matches)
    {
        var sql = $"SELECT value FROM (VALUES ({value})) AS t(value) WHERE {predicate}";
        var count = 0;
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(matches ? OneRow : NoRows);
    }

    /// <summary>Evaluates the pattern separately for each row and preserves null semantics.</summary>
    /// <param name="predicate">The predicate using a pattern column.</param>
    /// <param name="expected">Expected matching row count.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("value LIKE pattern", OneRow)]
    [Arguments("value NOT LIKE pattern", OneRow)]
    [Arguments("value ILIKE pattern", TwoRows)]
    [Arguments("value NOT ILIKE pattern", NoRows)]
    public async Task PatternCanComeFromColumn(string predicate, int expected)
    {
        var sql = $"SELECT value FROM (VALUES ('abc', 'a%'), ('ABC', 'a%'), ('abc', NULL), (NULL, '%')) AS t(value, pattern) WHERE {predicate}";
        var count = 0;
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid escape sequences.</summary>
    /// <param name="escape">The invalid escape literal.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("'abc!' ESCAPE '!'")]
    [Arguments("'abc' ESCAPE 'ab'")]
    public async Task InvalidEscapeThrowsDuringEnumeration(string escape)
    {
        var sql = $"SELECT value FROM (VALUES ('abc')) AS t(value) WHERE value LIKE {escape}";
        await Assert.That(async () =>
        {
            await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
            {
                _ = row;
            }
        }).Throws<FormatException>();
    }
}
