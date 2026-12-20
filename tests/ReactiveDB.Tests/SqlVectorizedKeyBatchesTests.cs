// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mixed grouping keys across multiple vector batches.</summary>
public sealed class SqlVectorizedKeyBatchesTests
{
    /// <summary>Repeated nullable keys and groups introduced after 4096 rows retain their aggregate state.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedKeysAcrossBatchesMatchRowEngine()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER, g BIGINT, s VARCHAR, v INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, "
            + "CASE WHEN i >= 4096 AND i % 10 = 0 THEN 99 WHEN i % 7 = 0 THEN NULL ELSE i % 3 END, "
            + "CASE WHEN i >= 4096 AND i % 10 = 0 THEN 99 WHEN i % 11 = 0 THEN NULL ELSE i % 4 END, "
            + "CASE WHEN i >= 4096 AND i % 10 = 0 THEN 'late' WHEN i % 5 = 0 THEN NULL WHEN i % 2 = 0 THEN 'even' ELSE 'odd' END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE i % 17 END FROM range(5000) r(i)",
            CancellationToken.None);

        const string terms = "k, g, s, COUNT(*) AS c, COUNT(v) AS n, SUM(v) AS total, MIN(v) AS lo, MAX(v) AS hi";
        var all = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {terms} FROM t GROUP BY k, g, s", SqlVectorizedFixture.Grouped);
        await Assert.That(all.StartsWith('!')).IsFalse();
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {terms} FROM t WHERE id >= 4096 GROUP BY k, g, s", SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(filtered.StartsWith('!')).IsFalse();

        var late = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k, s, COUNT(*) AS c FROM t WHERE k = 99 GROUP BY k, s", SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(late.Contains("c=Int64:90;", StringComparison.Ordinal)).IsTrue();
    }
}
