// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal CONTAINS literals in vectorized SQL predicates.</summary>
public sealed class VectorTextContainsTests
{
    /// <summary>Plan label for a filtered direct projection.</summary>
    private const string FilterProjection = "scan, filter, projection";

    /// <summary>Matches literals and compound predicates with ordinal SQL three-valued semantics.</summary>
    /// <param name="predicate">Text or compound condition.</param>
    /// <param name="expected">Expected ordered result rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("CONTAINS(s, '%')", "id=Int32:0;\nid=Int32:10;\n")]
    [Arguments("CONTAINS(s, '_')", "id=Int32:0;\nid=Int32:5;\nid=Int32:9;\n")]
    [Arguments("CONTAINS(s, 'can''t')", "id=Int32:2;\n")]
    [Arguments("CONTAINS(s, '🌍')", "id=Int32:2;\n")]
    [Arguments("CONTAINS(s, 'é')", "id=Int32:3;\n")]
    [Arguments("CONTAINS(s, '')", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:5;\nid=Int32:7;\nid=Int32:8;\nid=Int32:9;\nid=Int32:10;\n")]
    [Arguments("NOT CONTAINS(s, '%') AND id >= 5", "id=Int32:5;\nid=Int32:7;\nid=Int32:8;\nid=Int32:9;\n")]
    [Arguments("CONTAINS(s, '%') OR id = 6", "id=Int32:0;\nid=Int32:6;\nid=Int32:10;\n")]
    [Arguments("NOT (CONTAINS(s, '%') OR id < 3)", "id=Int32:3;\nid=Int32:4;\nid=Int32:5;\nid=Int32:7;\nid=Int32:8;\nid=Int32:9;\n")]
    [Arguments("NOT (CONTAINS(s, '%') AND id < 3)", "id=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:5;\nid=Int32:6;\nid=Int32:7;\nid=Int32:8;\nid=Int32:9;\nid=Int32:10;\n")]
    [Arguments("CONTAINS(s, '_') AND s LIKE '1%'", "id=Int32:0;\nid=Int32:9;\n")]
    [Arguments("CONTAINS(s, '%') OR s LIKE '%clair'", "id=Int32:0;\nid=Int32:3;\nid=Int32:4;\nid=Int32:10;\n")]
    [Arguments("NOT (CONTAINS(s, '_') OR s LIKE 'a%')", "id=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:7;\nid=Int32:10;\n")]
    public async Task Contains_CompoundPredicates_PreserveRows(string predicate, string expected)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT id FROM t WHERE {predicate}", FilterProjection);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Uses separate literal masks for aggregate-local filtering, excluding nulls.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Contains_AggregateFilters_KeepIndependentMasks()
    {
        var database = await CreateAsync();
        const string sql = "SELECT COUNT(*) FILTER (WHERE CONTAINS(s, '%')) AS percent_count, "
            + "COUNT(*) FILTER (WHERE CONTAINS(s, 'can''t')) AS quote_count, "
            + "COUNT(*) FILTER (WHERE CONTAINS(s, 'é')) AS accent_count, "
            + "COUNT(*) FILTER (WHERE CONTAINS(s, '')) AS nonnull_count FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.LocalAggregate);
        await Assert.That(result).IsEqualTo("percent_count=Int64:2;quote_count=Int64:1;accent_count=Int64:1;nonnull_count=Int64:10;\n");
    }

    /// <summary>Creates literal wildcard, quoted, composed and decomposed Unicode inputs.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0, '100%_done'), (1, 'abc'), (2, 'can''t🌍'), (3, 'éclair'), (4, 'éclair'), "
            + "(5, 'x_y'), (6, NULL), (7, ''), (8, 'apple'), (9, '100X_done'), (10, 'AP%LE')",
            CancellationToken.None);
        return database;
    }
}
