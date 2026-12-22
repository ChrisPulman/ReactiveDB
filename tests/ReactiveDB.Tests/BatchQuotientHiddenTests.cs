// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks quotient and remainder hidden keys during full batch sorting.</summary>
public sealed class BatchQuotientHiddenTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Expected lowering for hidden computed ordering keys.</summary>
    private const string SortPlan = "scan, sort, projection";

    /// <summary>Preserves nullable numeric ordering across row, scalar and vector execution.</summary>
    /// <param name="sql">Query whose computed ordering keys are omitted from the output.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT a, g FROM t ORDER BY b // 3 NULLS FIRST, b, a, g")]
    [Arguments("SELECT a, g FROM t ORDER BY b % 7 DESC NULLS LAST, b, a, g")]
    [Arguments("SELECT a, g FROM t ORDER BY d // 3.5 DESC NULLS LAST, d, a, g")]
    [Arguments("SELECT a, g FROM t ORDER BY d % 7.5 NULLS FIRST, d, a, g")]
    [Arguments("SELECT a, g FROM t ORDER BY b % 7 NULLS LAST, d // 3.5 DESC NULLS FIRST, b, d, a, g")]
    public async Task HiddenKeysMatchAllExecutionPaths(string sql)
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SortPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }
}
