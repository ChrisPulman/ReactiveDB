// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks percentage pages ordered by a computed DOUBLE secondary key.</summary>
public sealed class SqlSecondaryPercentTests
{
    /// <summary>Checks that sorting precedes percentage limiting and the offset.</summary>
    /// <param name="clause">Ordering and percentage page.</param>
    /// <param name="expected">Expected rows in order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY k ASC, d + d ASC NULLS LAST LIMIT 50% OFFSET 1", "id=Int32:3;\nid=Int32:0;\nid=Int32:2;\nid=Int32:5;\n")]
    [Arguments("ORDER BY k ASC, d + d DESC NULLS FIRST LIMIT 37.5% OFFSET 2", "id=Int32:3;\nid=Int32:1;\nid=Int32:6;\n")]
    [Arguments("ORDER BY k ASC, d + d ASC NULLS LAST LIMIT 100% OFFSET 6", "id=Int32:4;\nid=Int32:6;\n")]
    public async Task ComputedSecondaryPercentagePage(string clause, string expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER, d DOUBLE)", token);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0, 0, 2.0), (1, 0, 0.5), (2, 0, NULL), (3, 0, 1.0), "
            + "(4, 1, 2.5), (5, 1, -1.0), (6, 1, NULL), (7, 1, 0.0)", token);

        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT id FROM t {clause}", "scan, sort, projection");
        await Assert.That(actual).IsEqualTo(expected);
    }
}
