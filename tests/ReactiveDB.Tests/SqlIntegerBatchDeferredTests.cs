// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that integer output arithmetic is evaluated only for emitted lanes.</summary>
public sealed class SqlIntegerBatchDeferredTests
{
    /// <summary>Plan for filtered integer output.</summary>
    private const string FilteredPlan = "scan, filter, computed projection";

    /// <summary>Excluded, skipped and null lanes must not raise output overflow.</summary>
    /// <param name="type">Storage integer type.</param>
    /// <param name="maximum">Largest representable value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER", "2147483647")]
    [Arguments("BIGINT", "9223372036854775807")]
    public async Task DeferredOverflowMatchesRowEngine(string type, string maximum)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (id INTEGER, a {type}, b {type})", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t VALUES (0, {maximum}, 1), (1, 2, 1), (2, {maximum}, NULL)", CancellationToken.None);
        var valueType = type == "INTEGER" ? "Int32" : "Int64";
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a + b AS v FROM t WHERE id = 1", FilteredPlan);
        await Assert.That(filtered).IsEqualTo($"v={valueType}:3;\n");
        var skipped = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a + b AS v FROM t LIMIT 1 OFFSET 1", "scan, computed projection");
        await Assert.That(skipped).IsEqualTo($"v={valueType}:3;\n");
        var nullLane = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a + b AS v FROM t WHERE id = 2", FilteredPlan);
        await Assert.That(nullLane).IsEqualTo("v=:;\n");
        var ordered = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a + b AS v FROM t ORDER BY id DESC LIMIT 1 OFFSET 1", "scan, top n, computed projection");
        await Assert.That(ordered).IsEqualTo($"v={valueType}:3;\n");
        var emitted = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a + b AS v FROM t WHERE id = 0", FilteredPlan);
        await Assert.That(emitted).IsEqualTo("!OverflowException");
    }
}
