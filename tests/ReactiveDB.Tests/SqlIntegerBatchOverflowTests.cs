// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks checked integer arithmetic on every SQL execution path.</summary>
public sealed class SqlIntegerBatchOverflowTests
{
    /// <summary>Checks overflow before an enclosing expression can hide or promote it.</summary>
    /// <param name="type">Column type.</param>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Arithmetic operator.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INTEGER", "2147483647", "1", "+")]
    [Arguments("INTEGER", "-2147483648", "-1", "+")]
    [Arguments("INTEGER", "2147483647", "-1", "-")]
    [Arguments("INTEGER", "-2147483648", "1", "-")]
    [Arguments("INTEGER", "2147483647", "2", "*")]
    [Arguments("INTEGER", "-2147483648", "2", "*")]
    [Arguments("INTEGER", "-2147483648", "-1", "*")]
    [Arguments("BIGINT", "9223372036854775807", "1", "+")]
    [Arguments("BIGINT", "-9223372036854775808", "-1", "+")]
    [Arguments("BIGINT", "9223372036854775807", "-1", "-")]
    [Arguments("BIGINT", "-9223372036854775808", "1", "-")]
    [Arguments("BIGINT", "9223372036854775807", "2", "*")]
    [Arguments("BIGINT", "-9223372036854775808", "2", "*")]
    [Arguments("BIGINT", "-9223372036854775808", "-1", "*")]
    public async Task OverflowMatchesAcrossExecutionPaths(string type, string left, string right, string operation)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (a {type}, b {type}, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t SELECT {left}, {right}, 0.5 FROM range(4099)", CancellationToken.None);
        foreach (var expression in new[] { $"a {operation} b", $"(a {operation} b) * 0", $"(a {operation} b) + d" })
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {expression} AS value FROM t", "scan, computed projection");
            await Assert.That(result).IsEqualTo("!OverflowException");
        }
    }
}
