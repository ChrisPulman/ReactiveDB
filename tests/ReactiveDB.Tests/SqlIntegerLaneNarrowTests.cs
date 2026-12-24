// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unordered distinct projections over narrow integer storage lanes.</summary>
public sealed class SqlIntegerLaneNarrowTests
{
    /// <summary>The expected vectorized plan for a distinct projection.</summary>
    private const string DistinctPlan = "scan, distinct, projection";

    /// <summary>Distinct values for a nullable unsigned lane with its minimum and maximum.</summary>
    private const int ThreeValues = 3;

    /// <summary>Distinct values for a nullable lane with three non-null values.</summary>
    private const int FourValues = 4;

    /// <summary>Mixed-width keys preserve boundaries, nulls, and duplicates across scan batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctNarrowIntegerLanesMatchRowEngine()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a TINYINT, b SMALLINT, c UTINYINT, d USMALLINT, e UINTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT "
            + "CASE WHEN i % 8 IN (0, 4) THEN NULL WHEN i % 8 IN (1, 5) THEN -128 WHEN i % 8 IN (2, 6) THEN 127 ELSE 0 END, "
            + "CASE WHEN i % 8 IN (0, 5) THEN NULL WHEN i % 8 IN (1, 4) THEN -32768 WHEN i % 8 IN (2, 6) THEN 32767 ELSE 0 END, "
            + "CASE WHEN i % 8 IN (0, 6) THEN NULL WHEN i % 8 IN (2, 5) THEN 255 ELSE 0 END, "
            + "CASE WHEN i % 8 IN (0, 6) THEN NULL WHEN i % 8 IN (2, 4) THEN 65535 ELSE 0 END, "
            + "CASE WHEN i % 8 IN (0, 6) THEN NULL WHEN i % 8 IN (2, 4) THEN 4294967295 WHEN i % 8 = 5 THEN 2147483648 ELSE 0 END "
            + "FROM range(5000) r(i)", CancellationToken.None);

        (string Sql, int Count, string Low, string High)[] singleColumns =
        [
            ("SELECT DISTINCT a FROM t", FourValues, "a=SByte:-128;", "a=SByte:127;"),
            ("SELECT DISTINCT b FROM t", FourValues, "b=Int16:-32768;", "b=Int16:32767;"),
            ("SELECT DISTINCT c FROM t", ThreeValues, "c=Byte:0;", "c=Byte:255;"),
            ("SELECT DISTINCT d FROM t", ThreeValues, "d=UInt16:0;", "d=UInt16:65535;"),
            ("SELECT DISTINCT e FROM t", FourValues, "e=UInt32:0;", "e=UInt32:4294967295;"),
        ];
        foreach (var (sql, count, low, high) in singleColumns)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, DistinctPlan);
            await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(count);
            await Assert.That(result).Contains(low);
            await Assert.That(result).Contains(high);
            await Assert.That(result).Contains("=:;");
        }

        const int MixedCount = 7;
        var mixed = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT DISTINCT a, b, c, d, e FROM t", DistinctPlan);
        await Assert.That(mixed.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(MixedCount);
        await Assert.That(mixed).Contains("a=:;b=:;c=:;d=:;e=:;");
        await Assert.That(mixed).Contains("a=SByte:-128;b=Int16:-32768;c=Byte:0;d=UInt16:0;e=UInt32:0;");
        await Assert.That(mixed).Contains("a=SByte:127;b=Int16:32767;c=Byte:255;d=UInt16:65535;e=UInt32:4294967295;");
        await Assert.That(mixed).Contains("a=SByte:-128;b=:;c=Byte:255;d=UInt16:0;e=UInt32:2147483648;");
    }
}
