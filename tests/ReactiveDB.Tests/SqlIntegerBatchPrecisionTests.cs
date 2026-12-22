// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact BIGINT arithmetic in computed batch projections.</summary>
public sealed class SqlIntegerBatchPrecisionTests
{
    /// <summary>Expected computed plan.</summary>
    private const string Plan = "scan, computed projection";

    /// <summary>Checks integer subtraction before a subsequent floating-point promotion across batch boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeIntegerSubtractionPrecedesFloatingPromotion()
    {
        const int count = 4099;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (b BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL WHEN i % 2 = 0 THEN 9007199254740993 ELSE 9007199254740994 END FROM range(4099) r(i)",
            CancellationToken.None);

        string[] queries =
        [
            "SELECT (b - 9007199254740992) / 1 AS value FROM t",
            "SELECT (9007199254740995 - b) / 1 AS value FROM t",
        ];
        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
            await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(count);
            await Assert.That(result.Contains("value=:;", StringComparison.Ordinal)).IsTrue();
            await Assert.That(result.Contains("value=Double:1;", StringComparison.Ordinal)).IsTrue();
            await Assert.That(result.Contains("value=Double:2;", StringComparison.Ordinal)).IsTrue();
        }
    }

    /// <summary>Checks exact projected values, including legal results at both signed boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeIntegerProjectionsPreserveSignedResults()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (b BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (9007199254740993), (9223372036854775806), (-9223372036854775807), (NULL)",
            CancellationToken.None);

        var add = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT b + 1 AS value FROM t", Plan);
        await Assert.That(add).IsEqualTo("value=Int64:9007199254740994;\nvalue=Int64:9223372036854775807;\nvalue=Int64:-9223372036854775806;\nvalue=:;\n");

        var subtract = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT b - 1 AS value FROM t", Plan);
        await Assert.That(subtract).IsEqualTo("value=Int64:9007199254740992;\nvalue=Int64:9223372036854775805;\nvalue=Int64:-9223372036854775808;\nvalue=:;\n");
    }
}
