// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks peer-aware pagination with a computed secondary sort key.</summary>
public sealed class SqlSecondaryTiesTests
{
    /// <summary>Full sort operators.</summary>
    private const string SortPlan = "scan, sort, computed projection";

    /// <summary>Computed projection shared by peer queries.</summary>
    private const string Projection = "SELECT id, g, d * 2e0 AS score FROM t ";

    /// <summary>Checks complete composite peers, nulls, and offsets within a peer group.</summary>
    /// <param name="clause">Ordering and pagination.</param>
    /// <param name="expected">Expected ordered rows.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ORDER BY g NULLS LAST, score NULLS LAST FETCH FIRST 1 ROW WITH TIES", "id=Int32:2;g=Int32:1;score=Double:2;\nid=Int32:3;g=Int32:1;score=Double:2;\n")]
    [Arguments("ORDER BY g NULLS LAST, score NULLS LAST OFFSET 1 ROW FETCH NEXT 1 ROW WITH TIES", "id=Int32:3;g=Int32:1;score=Double:2;\n")]
    [Arguments(
        "ORDER BY g NULLS LAST, score NULLS LAST FETCH FIRST 3 ROWS WITH TIES",
        "id=Int32:2;g=Int32:1;score=Double:2;\nid=Int32:3;g=Int32:1;score=Double:2;\nid=Int32:1;g=Int32:1;score=Double:4;\n")]
    [Arguments("ORDER BY g NULLS LAST, score NULLS LAST OFFSET 4 ROWS FETCH NEXT 1 ROW WITH TIES", "id=Int32:4;g=Int32:1;score=:;\nid=Int32:10;g=Int32:1;score=:;\n")]
    [Arguments("ORDER BY g NULLS FIRST, score NULLS LAST FETCH FIRST 1 ROW WITH TIES", "id=Int32:7;g=:;score=Double:2;\nid=Int32:8;g=:;score=Double:2;\n")]
    public async Task ComputedSecondaryKeyDefinesBoundaryPeers(string clause, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, g INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,1,2e0), (2,1,1e0), (3,1,1e0), (4,1,NULL), (5,2,1e0), "
            + "(6,2,1e0), (7,NULL,1e0), (8,NULL,1e0), (9,1,3e0), (10,1,NULL)",
            CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, Projection + clause, SortPlan);
        await Assert.That(actual).IsEqualTo(expected);
    }
}
