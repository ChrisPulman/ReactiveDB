// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compound pattern predicates on each SQL execution path.</summary>
public sealed class SqlVectorizedPatternCompoundTests
{
    /// <summary>Plan for filtering and projecting input rows in scan order.</summary>
    private const string FilterProjection = "scan, filter, projection";

    /// <summary>Compound masks preserve candidates, null semantics, overlap, and input order.</summary>
    /// <param name="predicate">Predicate combining pattern and other conditions.</param>
    /// <param name="expected">Expected rendered identifiers in input order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("id >= 2 AND s LIKE 'a%'", "id=Int32:3;\nid=Int32:8;\n")]
    [Arguments("s LIKE 'a%' AND id >= 2", "id=Int32:3;\nid=Int32:8;\n")]
    [Arguments("s LIKE 'a%' OR id = 2", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:8;\n")]
    [Arguments("s LIKE 'a%' OR id < 3", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:8;\n")]
    [Arguments("NOT (s LIKE 'a%' OR id < 3)", "id=Int32:5;\nid=Int32:6;\nid=Int32:7;\n")]
    [Arguments("NOT ((s LIKE 'a%' AND n >= 3) OR s IS NULL)", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:5;\nid=Int32:6;\nid=Int32:7;\n")]
    [Arguments("NOT (NOT (s LIKE 'a%')) AND n IS NULL", "id=Int32:8;\n")]
    public async Task CompoundPredicatesPreserveRows(string predicate, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR, n INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0,'alpha',0),(1,'alpine',1),(2,'beta',2),(3,'alphabet',3),"
            + "(4,NULL,4),(5,'beta',NULL),(6,'ALPHA',6),(7,'',7),(8,'apple',NULL),(9,NULL,NULL)",
            CancellationToken.None);

        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT id FROM t WHERE {predicate}", FilterProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Overlapping branches retain scan order across batch boundaries and pagination.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CompoundPredicateAcrossBatchesPreservesPageOrder()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 5 = 0 THEN NULL WHEN i % 2 = 0 THEN 'alpha' ELSE 'beta' END FROM range(4100) r(i)",
            CancellationToken.None);
        const string sql = "SELECT id FROM t WHERE id >= 2046 AND (s LIKE 'a%' OR id < 2050) LIMIT 5";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilterProjection);
        await Assert.That(actual).IsEqualTo("id=Int32:2046;\nid=Int32:2047;\nid=Int32:2048;\nid=Int32:2049;\nid=Int32:2052;\n");
    }
}
