// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks pair predicates before projection, ordering, and pagination.</summary>
public sealed class SqlVectorPairProjectionTests
{
    /// <summary>Input rows covering three scan batches and a partial batch.</summary>
    private const int RecordCount = 6145;

    /// <summary>Filtered direct projection plan.</summary>
    private const string Projection = "scan, filter, projection";

    /// <summary>Filtered ordered direct projection plan.</summary>
    private const string Sort = "scan, filter, sort, projection";

    /// <summary>Filtered bounded ordered direct projection plan.</summary>
    private const string Top = "scan, filter, top n, projection";

    /// <summary>Filtered ordered computed projection plan.</summary>
    private const string ComputedSort = "scan, filter, sort, computed projection";

    /// <summary>Filtered bounded ordered computed projection plan.</summary>
    private const string ComputedTop = "scan, filter, top n, computed projection";

    /// <summary>Filtered computed projection plan.</summary>
    private const string Computed = "scan, filter, computed projection";

    /// <summary>Pair comparisons retain row and null associations through each projection path.</summary>
    /// <param name="sparse">Whether only a small fraction of input rows match.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PairPredicatesBeforeProjection(bool sparse)
    {
        const int topCount = 17;
        const int pageCount = 19;
        var database = await CreateAsync(sparse);
        (string Sql, string Plan, int Count)[] queries =
        [
            ("SELECT id, a, k, b, g FROM t WHERE a > k OR b < g ORDER BY id DESC", Sort, -1),
            ("SELECT id, a, k, b, g FROM t WHERE a > k OR b < g ORDER BY a NULLS LAST, id LIMIT 17 OFFSET 25", Top, topCount),
            ("SELECT id, a, b FROM t WHERE a > k OR b < g LIMIT 19 OFFSET 30", Projection, pageCount),
            ("SELECT id, d + d AS value FROM t WHERE a > k OR b < g ORDER BY id DESC", ComputedSort, -1),
            ("SELECT id, d + d AS value FROM t WHERE a > k OR b < g ORDER BY id LIMIT 17 OFFSET 25", ComputedTop, topCount),
            ("SELECT id, d + d AS value FROM t WHERE a > k OR b < g LIMIT 19 OFFSET 30", Computed, pageCount),
            ("SELECT id, a FROM t WHERE a > k OR b < g ORDER BY id LIMIT 10 OFFSET 10000", Top, 0),
        ];

        foreach (var (sql, plan, count) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
            await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
            if (count >= 0)
            {
                await Assert.That((sql, result.AsSpan().Count('\n'))).IsEqualTo((sql, count));
            }
            else
            {
                await Assert.That((sql, result.Length > 0)).IsEqualTo((sql, true));
            }
        }
    }

    /// <summary>Creates nullable pair operands and computed values with dense or sparse matches.</summary>
    /// <param name="sparse">Whether pair matches are sparse.</param>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync(bool sparse)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, k INTEGER, b BIGINT, g BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, "
            + $"CASE WHEN i % 17 = 0 THEN NULL WHEN {(sparse ? "i % 97 = 1" : "i % 7 <> 0")} THEN 2 ELSE 0 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE 1 END, "
            + $"CASE WHEN i % 19 = 0 THEN NULL WHEN {(sparse ? "i % 113 = 2" : "i % 11 <> 0")} THEN -1 ELSE 1 END, "
            + "CASE WHEN i % 23 = 0 THEN NULL ELSE 0 END, "
            + $"CASE WHEN i % 5 = 0 THEN NULL ELSE i * 0.25 END FROM range({RecordCount}) r(i)",
            CancellationToken.None);
        return database;
    }
}
