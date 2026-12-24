// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks stream allowances separately from indexed page storage.</summary>
public sealed class SqlStreamingLimitTests
{
    /// <summary>Checks that an explicit maximum count stays finite and that percentage inputs are unbounded.</summary>
    /// <param name="clause">Pagination clause.</param>
    /// <param name="expected">Upstream row allowance.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", long.MaxValue)]
    [Arguments("LIMIT ALL", long.MaxValue)]
    [Arguments("LIMIT 100% OFFSET 1", long.MaxValue)]
    [Arguments("LIMIT 50%", long.MaxValue)]
    [Arguments("LIMIT 2147483647", (long)int.MaxValue)]
    [Arguments("LIMIT 0%", 0L)]
    public async Task StreamAllowanceAsync(string clause, long expected)
    {
        var statement = SqlGrammar.Parse($"SELECT i FROM t {clause}");
        var page = SqlPercentLimit.Resolve(statement);
        await Assert.That(page.Limit).IsEqualTo(expected);
    }

    /// <summary>Includes the skipped prefix even when total cardinality exceeds signed 32-bit range.</summary>
    /// <param name="clause">Percentage token.</param>
    /// <param name="expected">Unclipped percentage page size.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("50", 2_147_483_647L)]
    [Arguments("12.5", 536_870_911L)]
    [Arguments("99.999999999999999999999999999999", 4_294_967_293L)]
    public async Task CountBeforeOffsetAsync(string clause, long expected)
    {
        var statement = SqlGrammar.Parse($"SELECT i FROM t LIMIT {clause}% OFFSET 2147483647");
        var page = SqlPercentLimit.Resolve(statement);
        var total = (long)page.PercentOffset + int.MaxValue;
        await Assert.That(page.Percent!.Value.Take(total)).IsEqualTo(expected);
    }
}
