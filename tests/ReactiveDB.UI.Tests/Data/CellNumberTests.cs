// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks how calculated numbers are written for reading.</summary>
public sealed class CellNumberTests
{
    /// <summary>Numbers with more digits than anybody reads are rounded. Prices, short numbers, whole numbers and other values stay exact.</summary>
    /// <param name="value">Stored value.</param>
    /// <param name="expected">Rounded text, or null when the exact text is shown.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(304.96175273108, "304.962")]
    [Arguments(-304.96175273108, "-304.962")]
    [Arguments(1234567.891234, "1234567.89")]
    [Arguments(0.000123456789, "0.000123457")]
    [Arguments(33.333333333333336, "33.3333")]
    [Arguments(2.000000000000001, "2")]
    [Arguments(1234.5678, null)]
    [Arguments(1234.56789, "1234.57")]
    [Arguments(0.1, null)]
    [Arguments(123456789.0, null)]
    [Arguments(double.NaN, null)]
    [Arguments(double.PositiveInfinity, null)]
    [Arguments(1_234_567_890_123L, null)]
    [Arguments("304.96175273108", null)]
    [Arguments(null, null)]
    public async Task LongNumbersAreRounded(object? value, string? expected) => await Assert.That(CellNumber.Rounded(value)).IsEqualTo(expected);

    /// <summary>Averages of a server are decimals, and so many digits are not useful there either.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LongDecimalsAreRounded()
    {
        const decimal average = 33.333333333333333333M;
        const decimal price = 1_234_567.12M;
        await Assert.That(CellNumber.Rounded(average)).IsEqualTo("33.3333");
        await Assert.That(CellNumber.Rounded(price)).IsEqualTo("1234567.12");
    }
}
