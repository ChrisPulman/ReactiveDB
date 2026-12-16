// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises scalar expressions within SQL WHERE predicates.</summary>
public sealed class SqlScalarWhereTests
{
    /// <summary>The second value.</summary>
    private const int Two = 2;

    /// <summary>The fourth value.</summary>
    private const int Four = 4;

    /// <summary>Checks arithmetic, grouped predicates, and logical precedence on a series.</summary>
    /// <param name="predicate">The WHERE predicate.</param>
    /// <param name="expected">The expected series values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("NULLIF(i, 2) IS NULL", new long[] { 2 })]
    [Arguments("(i + 1) * 2 = 6", new long[] { 2 })]
    [Arguments("i + 1 * 2 = 4", new long[] { 2 })]
    [Arguments("((i + 1) * 2 >= 6 AND i < 4) OR i = 0", new long[] { 0, 2, 3 })]
    [Arguments("NOT ((i + 1) * 2 < 6 OR i = 4)", new long[] { 2, 3 })]
    [Arguments("(i + 1) BETWEEN 2 + 1 AND 2 * 2", new long[] { 2, 3 })]
    [Arguments("i + 1 IN (1 + 1, 2 * 2)", new long[] { 1, 3 })]
    public async Task ArithmeticPredicatesFilterSeries(string predicate, long[] expected)
    {
        var rows = await ReadRowsAsync($"SELECT i FROM range(5) AS t(i) WHERE {predicate}");
        await Assert.That(rows.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index]["i"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Checks scalar functions and concatenation in comparisons and null predicates.</summary>
    /// <param name="predicate">The WHERE predicate.</param>
    /// <param name="expected">The matching row identifiers.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("UPPER(name) = 'ALICE'", new[] { 1 })]
    [Arguments("COALESCE(name, 'missing') = 'missing'", new[] { 3 })]
    [Arguments("NULLIF(name, 'bob') IS NULL", new[] { 2, 3 })]
    [Arguments("CONCAT(name, '!') = 'bob!'", new[] { 2 })]
    [Arguments("name || '!' = 'alice!'", new[] { 1 })]
    [Arguments("UPPER(COALESCE(name, 'missing')) IN ('ALICE', 'MISSING')", new[] { 1, 3 })]
    public async Task ScalarPredicatesFilterValues(string predicate, int[] expected)
    {
        var rows = await ReadRowsAsync($"SELECT id FROM (VALUES (1, 'alice'), (2, 'bob'), (3, NULL), (4, 'eve')) AS t(id, name) WHERE {predicate}");
        await Assert.That(rows.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Checks nested function calls and arithmetic on both comparison sides.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedExpressionsFilterValues()
    {
        const string sql = "SELECT id FROM (VALUES (1, 'a'), (2, 'b'), (3, NULL), (4, 'd')) AS t(id, name) WHERE (id + 1) * 2 >= 6 AND (UPPER(COALESCE(name, 'x')) = 'B' OR CONCAT(name, '!') = 'd!')";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(Two);
        await Assert.That(rows[1]["id"]).IsEqualTo(Four);
    }

    /// <summary>Rejects incomplete arithmetic and function expressions in predicates.</summary>
    /// <param name="predicate">The malformed predicate.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("(i + ) = 2")]
    [Arguments("(i + 1 = 2")]
    [Arguments("i + 1 =")]
    [Arguments("UPPER(i, ) = 'A'")]
    [Arguments("i IN (1 +, 2)")]
    [Arguments("i BETWEEN 1 + AND 3")]
    public async Task MalformedScalarPredicatesThrow(string predicate) =>
        await Assert.That(async () => await ReadRowsAsync($"SELECT i FROM range(5) AS t(i) WHERE {predicate}")).Throws<FormatException>();

    /// <summary>Reads a query without using LINQ.</summary>
    /// <param name="sql">The SQL query.</param>
    /// <returns>The query rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
