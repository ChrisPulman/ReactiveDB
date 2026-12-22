// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact decimal window interpolation.</summary>
public sealed class FillExactTests
{
    /// <summary>Preserves wide coefficients and the maximum input scale.</summary>
    /// <param name="left">Left sample text.</param>
    /// <param name="right">Right sample text.</param>
    /// <param name="expected">Expected midpoint text.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("1.0", "2.00", "1.50")]
    [Arguments("0.01", "0.02", "0.02")]
    [Arguments("0.02", "0.03", "0.02")]
    [Arguments("-0.01", "-0.02", "-0.02")]
    [Arguments("99999999999999999999999999999999999997", "99999999999999999999999999999999999999", "99999999999999999999999999999999999998")]
    public async Task Midpoint(string left, string right, string expected)
    {
        var result = FillProbe.Mid(ExactDecimal.Parse(left), ExactDecimal.Parse(right));
        await Assert.That(result).IsEqualTo((object)ExactDecimal.Parse(expected));
    }

    /// <summary>Returns null when extrapolation exceeds the coefficient limit.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task OverflowReturnsNull()
    {
        const int last = 2;
        var result = FillProbe.At(
            [0M, 1M, (decimal)last],
            [ExactDecimal.Parse("99999999999999999999999999999999999998"), ExactDecimal.Parse("99999999999999999999999999999999999999"), null],
            last);
        await Assert.That(result).IsNull();
    }

    /// <summary>Handles mixed physical decimal representations and large coordinate spans.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedStorage()
    {
        const decimal two = 2M;
        var high = ExactDecimal.Parse("2.00");
        await Assert.That(FillProbe.Mid(0M, high)).IsEqualTo((object)ExactDecimal.Parse("1.00"));
        await Assert.That(FillProbe.Mid(high, 0M)).IsEqualTo((object)ExactDecimal.Parse("1.00"));
        const decimal half = 0.5M;
        await Assert.That(FillProbe.At([decimal.MinValue, 0M, decimal.MaxValue], [0M, null, 1M], 1)).IsEqualTo((object)half);
        await Assert.That(FillProbe.At([0M, 1M, two], [0M, decimal.MaxValue, null], (int)two)).IsNull();
        await Assert.That(FillProbe.Mid(decimal.MinValue, decimal.MaxValue)).IsEqualTo((object)0M);
        await Assert.That(FillProbe.At([decimal.MinValue, 0M, decimal.MaxValue], [0M, null, two], 1)).IsEqualTo((object)1M);
    }
}
