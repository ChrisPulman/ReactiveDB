// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks single nullable DOUBLE grouping keys across execution paths.</summary>
public sealed class SqlVectorizedDoubleSingleGroupTests
{
    /// <summary>Grouped projections and reductions over the key and a separate value.</summary>
    private const string Terms = "k, COUNT(*) AS rows, COUNT(k) AS keys, COUNT(v) AS present, SUM(k) AS key_sum, MIN(k) AS key_min, MAX(k) AS key_max, SUM(v) AS total, MIN(v) AS lo, MAX(v) AS hi";

    /// <summary>Null and repeated fractional keys form separate groups with the expected counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullableKeysAndSameColumnReductions()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k DOUBLE, v INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL,1), (1.5,2), (NULL,NULL), (-2.5,3), (1.5,NULL), (-2.5,4)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {Terms} FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Contains("k=:;rows=Int64:2;keys=Int64:0;present=Int64:1;key_sum=:;key_min=:;key_max=:;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("k=Double:1.5;rows=Int64:2;keys=Int64:2;present=Int64:1;key_sum=Decimal:3.0;key_min=Double:1.5;key_max=Double:1.5;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("k=Double:-2.5;rows=Int64:2;keys=Int64:2;present=Int64:2;key_sum=Decimal:-5.0;key_min=Double:-2.5;key_max=Double:-2.5;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Checks empty and multibatch inputs, including sparse and empty filters.</summary>
    /// <param name="rows">Number of generated rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(5000)]
    public async Task GeneratedGroupsAcrossBatches(int rows)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k DOUBLE, v INTEGER)", CancellationToken.None);
        var count = rows.ToString(CultureInfo.InvariantCulture);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i >= 4096 AND i % 10 = 0 THEN 99.5 "
            + "WHEN i % 7 = 0 THEN NULL ELSE (i % 9) * 0.5 - 2 END, "
            + $"CASE WHEN i % 11 = 0 THEN NULL ELSE i % 13 END FROM range({count}) r(i)", CancellationToken.None);
        var all = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {Terms} FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
        await Assert.That(all.StartsWith('!')).IsFalse();
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {Terms} FROM t WHERE id >= 4096 GROUP BY k", SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(filtered.StartsWith('!')).IsFalse();
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {Terms} FROM t WHERE id < 0 GROUP BY k", SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(empty).IsEqualTo(string.Empty);
    }
}
