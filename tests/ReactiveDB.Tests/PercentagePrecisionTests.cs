// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cardinality at decimal precision boundaries for pagination and sampling.</summary>
public sealed class PercentagePrecisionTests
{
    /// <summary>Truncates or rounds only after multiplying by the full cardinality.</summary>
    /// <param name="suffix">SQL slice or sample.</param>
    /// <param name="expected">Expected row count from three rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LIMIT 33.333333333333333333333333333%", 0)]
    [Arguments("ORDER BY i DESC LIMIT 66.666666666666666666666666666% OFFSET 1", 1)]
    [Arguments("LIMIT 33.333333333333333333333333334%", 1)]
    [Arguments("LIMIT 100.000000000000000000000000000000%", 3)]
    [Arguments("LIMIT 0.00000000000000000000000000001%", 0)]
    [Arguments("LIMIT 49.9999999999999999999999999999%", 1)]
    [Arguments("LIMIT 0.0000000000000000000000000001%", 0)]
    [Arguments("USING SAMPLE 16.666666666666666666666666666% (reservoir, 7)", 0)]
    [Arguments("USING SAMPLE 16.666666666666666666666666667% (reservoir, 7)", 1)]
    [Arguments("TABLESAMPLE reservoir(50 PERCENT) REPEATABLE (7)", 2)]
    [Arguments("USING SAMPLE 50.0% (reservoir, 7)", 2)]
    public async Task ExactCardinality(string suffix, int expected)
    {
        var rows = new Database().Current.QuerySql($"SELECT i FROM range(3) t(i) {suffix}", CancellationToken.None);
        await Assert.That(await rows.CountAsync()).IsEqualTo(expected);
    }

    /// <summary>Rejects literal underflow, rounding and overflow before scanning.</summary>
    /// <param name="suffix">Unrepresentable SQL percentage.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LIMIT 100.00000000000000000000000000001%")]
    [Arguments("LIMIT 101.00000000000000000000000000001%")]
    [Arguments("USING SAMPLE 100.0000000000000000000000000001%")]
    [Arguments("TABLESAMPLE reservoir(0.00000000000000000000000000001 PERCENT)")]
    public async Task RejectsRoundedPercentages(string suffix) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT i FROM range(3) t(i) {suffix}", CancellationToken.None).CountAsync()).Throws<FormatException>();

    /// <summary>Exercises the largest supported cardinality without buffering billions of rows.</summary>
    /// <param name="text">Percentage token.</param>
    /// <param name="floor">Page size.</param>
    /// <param name="nearest">Reservoir size.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("100", int.MaxValue, int.MaxValue)]
    [Arguments("99.99999999999999999999999999", 2_147_483_646, int.MaxValue)]
    [Arguments("50", 1_073_741_823, 1_073_741_824)]
    [Arguments("49.999999999999999999999999999", 1_073_741_823, 1_073_741_823)]
    [Arguments("0.0000000000000000000000000001", 0, 0)]
    public async Task MaximumCardinality(string text, int floor, int nearest)
    {
        var percent = SqlPercentage.Parse(text);
        await Assert.That(SqlPercentage.Count(int.MaxValue, percent, false)).IsEqualTo(floor);
        await Assert.That(SqlPercentage.Count(int.MaxValue, percent, true)).IsEqualTo(nearest);
    }
}
