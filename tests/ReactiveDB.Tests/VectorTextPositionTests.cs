// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized ordinal text-position predicates.</summary>
public sealed class VectorTextPositionTests
{
    /// <summary>Plan for a filtered direct projection.</summary>
    private const string FilterProjection = "scan, filter, projection";

    /// <summary>Compares exact selected identifiers across row, scalar-batch, and vector execution.</summary>
    /// <param name="predicate">Position comparison over fixture columns.</param>
    /// <param name="expected">Expected identifiers in input order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("INSTR(s, n) = 3", "id=Int32:0;\n")]
    [Arguments("STRPOS(s, n) = 3", "id=Int32:0;\n")]
    [Arguments("INSTR(s, 'x') = 3", "id=Int32:0;\nid=Int32:1;\n")]
    [Arguments("STRPOS(s, '😀') = 2", "id=Int32:1;\nid=Int32:7;\n")]
    [Arguments("0 = INSTR(s, 'x')", "id=Int32:3;\nid=Int32:4;\nid=Int32:6;\nid=Int32:8;\n")]
    [Arguments("STRPOS(s, n) <> 0", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:7;\n")]
    [Arguments("INSTR(s, n) != 0", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:7;\n")]
    [Arguments("2 > STRPOS(s, n)", "id=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:8;\n")]
    [Arguments("STRPOS(s, n) <= 1", "id=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:8;\n")]
    [Arguments("INSTR(s, n) > 3", "id=Int32:7;\n")]
    [Arguments("6 <= STRPOS(s, n)", "id=Int32:7;\n")]
    [Arguments("STRPOS(s, n) BETWEEN 2 AND 3", "id=Int32:0;\nid=Int32:1;\n")]
    [Arguments("INSTR(s, n) NOT BETWEEN 1 AND 2", "id=Int32:0;\nid=Int32:4;\nid=Int32:7;\nid=Int32:8;\n")]
    [Arguments("NOT (STRPOS(s, n) = 0)", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:7;\n")]
    [Arguments("INSTR(s, '') = 1", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:6;\nid=Int32:7;\nid=Int32:8;\n")]
    [Arguments("-1 < STRPOS(s, n)", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:7;\nid=Int32:8;\n")]
    public async Task PositionPredicates_SelectExpectedRows(string predicate, string expected)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT id FROM t WHERE {predicate}", FilterProjection);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Preserves null rejection and separate selection masks in global and grouped aggregate filters.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AggregateFilters_UseIndependentPositionSelections()
    {
        var database = await CreateAsync();
        const string terms = "COUNT(*) AS rows_seen, COUNT(*) FILTER (WHERE INSTR(s, n) = 0) AS absent, "
            + "COUNT(*) FILTER (WHERE 2 <= STRPOS(s, n)) AS later, COUNT(*) FILTER (WHERE STRPOS(s, n) BETWEEN 1 AND 2) AS initial";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT {terms} FROM t", SqlVectorizedFixture.LocalAggregate);
        await Assert.That(result).IsEqualTo("rows_seen=Int64:9;absent=Int64:2;later=Int64:3;initial=Int64:3;\n");
        var grouped = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT g, {terms} FROM t GROUP BY g", SqlVectorizedFixture.LocalGrouped);
        string[] expected =
        [
            "g=Int32:0;rows_seen=Int64:2;absent=Int64:0;later=Int64:2;initial=Int64:1;",
            "g=Int32:1;rows_seen=Int64:3;absent=Int64:1;later=Int64:0;initial=Int64:2;",
            "g=Int32:2;rows_seen=Int64:4;absent=Int64:1;later=Int64:1;initial=Int64:0;",
        ];
        await Assert.That(grouped.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
    }

    /// <summary>Retains scalar-coordinate matching after multiple vector batches and an outer predicate.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PositionAcrossBatches_ResetsSelections()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 4 = 0 THEN '😀x' WHEN i % 4 = 1 THEN 'no' WHEN i % 4 = 2 THEN NULL ELSE 'x' END FROM range(4101) r(i)",
            CancellationToken.None);
        const string query = "SELECT id FROM t WHERE id >= 4096 AND INSTR(s, 'x') = 2";
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(database, query, FilterProjection);
        await Assert.That(rows).IsEqualTo("id=Int32:4096;\nid=Int32:4100;\n");
        const string aggregate = "SELECT COUNT(*) AS n, COUNT(*) FILTER (WHERE STRPOS(s, 'x') = 2) AS matched FROM t WHERE id >= 4096";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, aggregate, SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(result).IsEqualTo("n=Int64:5;matched=Int64:2;\n");
    }

    /// <summary>Builds inputs with empty, null, absent, supplementary and combining characters.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR, n VARCHAR, g INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0, '😀ax', 'x', 0), (1, 'a😀x', '😀', 0), (2, 'x', 'x', 1), "
            + "(3, '', '', 1), (4, 'abc', 'z', 1), (5, NULL, 'x', 2), (6, 'abc', NULL, 2), "
            + "(7, 'a😀é😀x', 'x', 2), (8, 'X', 'x', 2)", CancellationToken.None);
        return database;
    }
}
