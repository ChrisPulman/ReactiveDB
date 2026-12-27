// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that WHERE reads input columns when a projection alias reuses their names.</summary>
public sealed class SqlFilterAliasPrecedenceTests
{
    /// <summary>Filters stored rows by the input column on the row and batch engines.</summary>
    /// <param name="query">Projection, filter and optional ordering.</param>
    /// <param name="column">Output column to compare.</param>
    /// <param name="expected">Expected output values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id AS v FROM items WHERE v = 2", "v", new[] { 1, 3 })]
    [Arguments("SELECT id v FROM items WHERE v IN (2)", "v", new[] { 1, 3 })]
    [Arguments("SELECT id AS v FROM items WHERE v + 0 = 2", "v", new[] { 1, 3 })]
    [Arguments("SELECT v AS id, id AS v FROM items WHERE v = 2", "v", new[] { 1, 3 })]
    [Arguments("SELECT id AS v FROM items WHERE v = 2 ORDER BY v DESC", "v", new[] { 3, 1 })]
    [Arguments("SELECT id AS v FROM items WHERE v = 2 ORDER BY v DESC LIMIT 1", "v", new[] { 3 })]
    [Arguments("SELECT id AS v FROM items WHERE v = 3", "v", new int[0])]
    [Arguments("SELECT id AS other FROM items WHERE v = 2", "other", new[] { 1, 3 })]
    public async Task FilterUsesInputColumn(string query, string column, int[] expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER, v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1,2),(2,9),(3,2)", CancellationToken.None);
        var plan = await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {query}", SqlVectorizedFixture.Vectorized);
        await Assert.That(plan).IsNotEqualTo(SqlVectorizedFixture.None);
        var rows = await database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][column]).IsEqualTo(expected[index]);
        }
    }
}
