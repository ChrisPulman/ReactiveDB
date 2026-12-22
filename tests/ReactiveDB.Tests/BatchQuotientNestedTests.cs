// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested quotient projections across row and batch execution modes.</summary>
public sealed class BatchQuotientNestedTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>The expected lowered operators.</summary>
    private const string ProjectionPlan = "scan, computed projection";

    /// <summary>Narrow quotient results and literal divisors compose with floating and ordinary arithmetic.</summary>
    /// <param name="expression">Nested arithmetic projection.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("(s // divisor) + d")]
    [Arguments("d + (s % divisor)")]
    [Arguments("(s // divisor) * d")]
    [Arguments("d * (s % divisor)")]
    [Arguments("(s // 2) + d")]
    [Arguments("(s % 3) * d")]
    [Arguments("((s // divisor) % 3) + d")]
    [Arguments("((s % divisor) // 2) * d")]
    [Arguments("(s // divisor) + (s % divisor)")]
    [Arguments("(s // divisor) * (s % divisor)")]
    public async Task NestedProjectionMatchesAllExecutionModes(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s SMALLINT, divisor SMALLINT, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 61 - 30 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL WHEN i % 17 = 0 THEN 0 ELSE i % 5 + 1 END, "
            + $"CASE WHEN i % 7 = 0 THEN NULL ELSE (i % 11) * 0.5 END FROM range({RecordCount}) r(i)",
            CancellationToken.None);

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT {expression} AS value FROM t", ProjectionPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(RecordCount);
        await Assert.That(result.Contains("value=:;", StringComparison.Ordinal)).IsTrue();
    }
}
