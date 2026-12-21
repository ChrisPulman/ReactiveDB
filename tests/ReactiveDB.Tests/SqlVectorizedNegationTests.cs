// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks negated batch predicates preserve row-engine three-valued logic.</summary>
public sealed class SqlVectorizedNegationTests
{
    /// <summary>Checks operator inversions, nested negation and De Morgan rewrites against row evaluation.</summary>
    /// <param name="predicate">Negated predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("NOT (a = 1)")]
    [Arguments("NOT (a <> 1)")]
    [Arguments("NOT (a != 1)")]
    [Arguments("NOT (a < 1)")]
    [Arguments("NOT (a <= 1)")]
    [Arguments("NOT (a > 1)")]
    [Arguments("NOT (a >= 1)")]
    [Arguments("NOT (1 = a)")]
    [Arguments("NOT (1 <> a)")]
    [Arguments("NOT (1 < a)")]
    [Arguments("NOT (1 <= a)")]
    [Arguments("NOT (1 > a)")]
    [Arguments("NOT (1 >= a)")]
    [Arguments("NOT (a IS NULL)")]
    [Arguments("NOT (a IS NOT NULL)")]
    [Arguments("NOT (n IS NULL)")]
    [Arguments("NOT (n = 1)")]
    [Arguments("NOT (NOT (a > 1))")]
    [Arguments("NOT (NOT (NOT (a > 1)))")]
    [Arguments("NOT (a > 1 AND d < 0.5)")]
    [Arguments("NOT (a > 1 OR d < 0.5)")]
    [Arguments("NOT ((a IS NULL OR d > 1.5) AND NOT (b < 0))")]
    [Arguments("NOT (d BETWEEN -1.5 AND 2.5)")]
    [Arguments("NOT (s BETWEEN 'a' AND 'z')")]
    [Arguments("NOT (s BETWEEN 'y' AND 'z') OR NOT (n IS NULL)")]
    public async Task MatchesRowEngine(string predicate)
    {
        const int rows = 2051;
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        _ = await database.ExecuteSqlAsync("UPDATE t SET s = NULL WHERE a IS NULL", CancellationToken.None);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS n FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
    }
}
