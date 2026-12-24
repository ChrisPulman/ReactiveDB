// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact decimal order and duplicate elimination across physical batches.</summary>
public sealed class SqlDecimalBatchOrderTests
{
    /// <summary>Full ordering with computed outputs.</summary>
    private const string Sort = "scan, sort, computed projection";

    /// <summary>Unordered duplicate elimination with computed outputs.</summary>
    private const string Distinct = "scan, distinct, computed projection";

    /// <summary>Checks adjacent coefficients that round to the same double and null peers.</summary>
    /// <param name="suffix">Ordering and page policy.</param>
    /// <param name="plan">Expected lowering.</param>
    /// <param name="ids">Expected source identities in stable order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY score", Sort, "2,3,4,1,6,5")]
    [Arguments("ORDER BY score DESC NULLS FIRST, g DESC", Sort, "5,1,6,2,3,4")]
    [Arguments("ORDER BY score, g DESC FETCH FIRST 1 ROW WITH TIES", Sort, "2,3")]
    [Arguments("ORDER BY score OFFSET 1 ROW FETCH NEXT 1 ROW WITH TIES", Sort, "3,4")]
    [Arguments("ORDER BY score DESC LIMIT 2", "scan, top n, computed projection", "1,6")]
    [Arguments("ORDER BY g, score DESC NULLS LAST", Sort, "6,1,4,5,2,3")]
    public async Task OrderRetainsExactPeers(string suffix, string plan, string ids)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, b BIGINT, g INTEGER)", token);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,9007199254740993,1),(2,9007199254740992,2),(3,9007199254740992,2),"
            + "(4,9007199254740992,1),(5,NULL,1),(6,9007199254740993,0)", token);
        var sql = $"SELECT id, b * 0.01 AS score, g FROM t {suffix}";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        var expected = ids.Split(',');
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(int.Parse(expected[index], System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Checks carries across the low word and keys with identical low bits but different signs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SignedWordBoundaries()
    {
        const string ordered = "SELECT id FROM t ORDER BY b * 0.01";
        const string distinct = "SELECT DISTINCT ON (b * 0.01) id FROM t";
        const string expected = "id=Int32:3;\nid=Int32:1;\nid=Int32:2;\nid=Int32:4;\nid=Int32:5;\nid=Int32:6;\nid=Int32:7;\nid=Int32:8;\nid=Int32:9;\n";
        const string unique = "id=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:5;\nid=Int32:6;\nid=Int32:8;\n";
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, b BIGINT)", token);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,-4294967296),(2,-4294967295),(3,-4294967297),(4,-1),"
            + "(5,0),(6,4294967296),(7,4294967296),(8,NULL),(9,NULL)", token);
        var all = await SqlVectorizedFixture.AssertEquivalentAsync(db, ordered, "scan, sort, projection");
        await Assert.That(all).IsEqualTo(expected);
        var first = await SqlVectorizedFixture.AssertEquivalentAsync(db, distinct, "scan, distinct, projection");
        await Assert.That(first).IsEqualTo(unique);
    }

    /// <summary>Verifies signed boundaries, hidden expressions, multiple decimal keys and batch tails.</summary>
    /// <param name="sql">Projection and result modifiers.</param>
    /// <param name="plan">Expected lowering.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT b + 0.01 AS x, a * 0.5 AS y FROM t ORDER BY y, x, a", Sort)]
    [Arguments("SELECT b * 0.01 AS x, g + 0.25 AS y FROM t ORDER BY x, y DESC, s", Sort)]
    [Arguments("SELECT a, b FROM t ORDER BY b + 0.01 DESC, a LIMIT 29 OFFSET 5", "scan, top n, projection")]
    [Arguments("SELECT DISTINCT b + 0.01 AS x, g + 0.25 AS y, s FROM t", Distinct)]
    [Arguments("SELECT DISTINCT a * 0.125 AS x FROM t", Distinct)]
    [Arguments("SELECT DISTINCT b / 1.25 AS x FROM t", Distinct)]
    public async Task CompareBatches(string sql, string plan)
    {
        const int count = 4099;
        var db = await SqlVectorizedFixture.CreateAsync(count);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }
}
