// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises qualified outer references in SQL subquery predicates.</summary>
public sealed class CorrelatedPredicateTests
{
    /// <summary>Third input value.</summary>
    private const int Two = 2;

    /// <summary>Fourth input value.</summary>
    private const int Three = 3;

    /// <summary>Evaluates each predicate against every outer row, including empty inner results.</summary>
    /// <param name="predicate">The correlated predicate.</param>
    /// <param name="expected">The expected ordered outer values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("EXISTS (SELECT 1 FROM range(2) b(j) WHERE b.j = a.i)", new[] { 0, 1 })]
    [Arguments("NOT EXISTS (SELECT 1 FROM range(2) b(j) WHERE b.j = a.i)", new[] { Two, Three })]
    [Arguments("a.i IN (SELECT b.j FROM range(2) b(j) WHERE b.j <= a.i)", new[] { 0, 1 })]
    [Arguments("a.i NOT IN (SELECT b.j FROM range(2) b(j) WHERE b.j <= a.i)", new[] { Two, Three })]
    [Arguments("a.i > ANY (SELECT b.j FROM range(2) b(j) WHERE b.j = a.i - 1)", new[] { 1, Two })]
    [Arguments("a.i > ALL (SELECT b.j FROM range(2) b(j) WHERE b.j = a.i - 1)", new[] { 0, 1, Two, Three })]
    [Arguments("a.i > ALL (SELECT b.j FROM range(2) b(j) WHERE b.j >= a.i)", new[] { Two, Three })]
    [Arguments("a.i IN (SELECT CASE WHEN b.j = 0 THEN NULL ELSE b.j END FROM range(2) b(j) WHERE b.j <= a.i)", new[] { 1 })]
    [Arguments("a.i NOT IN (SELECT CASE WHEN b.j = 0 THEN NULL ELSE b.j END FROM range(2) b(j) WHERE b.j <= a.i)", new int[0])]
    [Arguments("a.i = ANY (SELECT CASE WHEN b.j = 0 THEN NULL ELSE b.j END FROM range(2) b(j) WHERE b.j <= a.i)", new[] { 1 })]
    [Arguments("a.i <> ALL (SELECT CASE WHEN b.j = 0 THEN NULL ELSE b.j END FROM range(2) b(j) WHERE b.j <= a.i)", new int[0])]
    [Arguments("CASE WHEN a.i = 1 THEN NULL ELSE a.i END NOT IN (SELECT b.j FROM range(2) b(j) WHERE b.j <= a.i)", new[] { Two, Three })]
    [Arguments("EXISTS (SELECT 1 FROM range(2) a(i) WHERE a.i = 1)", new[] { 0, 1, Two, Three })]
    public async Task PredicatesUseCurrentOuterRow(string predicate, int[] expected)
    {
        var sql = $"SELECT i FROM range(4) a(i) WHERE {predicate} ORDER BY i";
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        await Assert.That(rows.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index]["i"]).IsEqualTo((long)expected[index]);
        }
    }
}
