// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks half-to-even rounding and its compact alias.</summary>
public sealed class RoundBankersTests
{
    /// <summary>Verifies positive and negative ties, decimal places and nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AliasAndTies()
    {
        const decimal two = 2M;
        const decimal four = 4M;
        const int down = 120;
        const int up = 140;
        const decimal fractionDown = 1.24M;
        const decimal fractionUp = 1.26M;
        const int original = 125;
        const decimal fractional = 1.5M;
        await GroupingAssertions.CheckAsync(
            "SELECT roundbankers(2.5,0), roundbankers(3.5,0), roundbankers(-2.5,0), roundbankers(-3.5,0), "
            + "roundbankers(125,-1), roundbankers(135,-1), round_even(1.245,2), roundbankers(1.255,2), roundbankers(NULL,0), roundbankers(1,NULL)",
            [[two, four, -two, -four, down, up, fractionDown, fractionUp, null, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT roundbankers(125,-2147483648), roundbankers(125,2147483647), round_even(1.5,-29), roundbankers(1.5,29)",
            [[0, original, 0M, fractional]]);
    }

    /// <summary>Checks extreme fixed-point scales and overflow.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DecimalBoundary()
    {
        const decimal midpoint = 50000000000000000000000000000M;
        var columns = new Dictionary<string, Func<decimal, object?>> { ["v"] = static row => row };
        var row = await new[] { midpoint }.ToAsyncEnumerable().QuerySql("SELECT round_even(v,-29) AS r FROM inputs", columns).SingleAsync();
        await Assert.That(row["r"]).IsEqualTo(0M);
        await Assert.That(async () => await new[] { decimal.MaxValue }.ToAsyncEnumerable().QuerySql("SELECT roundbankers(v,-29) FROM inputs", columns).SingleAsync()).Throws<OverflowException>();
        await Assert.That(async () => await new[] { midpoint }.ToAsyncEnumerable().QuerySql("SELECT round(v,-29) FROM inputs", columns).SingleAsync()).Throws<OverflowException>();
        var truncated = await new[] { decimal.MaxValue }.ToAsyncEnumerable().QuerySql("SELECT trunc(v,-29) AS r FROM inputs", columns).SingleAsync();
        await Assert.That(truncated["r"]).IsEqualTo(0M);
    }

    /// <summary>Rejects malformed calls and operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidCalls()
    {
        string[] invalid = ["SELECT roundbankers(1)", "SELECT roundbankers(1,2,3)", "SELECT roundbankers(true,0)", "SELECT roundbankers(1,'x')"];
        foreach (var sql in invalid)
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
