// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises exact ordering of SQLite integers and real values.</summary>
public sealed class SqliteSeekNumberTests
{
    /// <summary>Compares integers with finite reals and infinities without rounding the integer.</summary>
    /// <param name="integer">The integer operand.</param>
    /// <param name="real">The non-NaN real operand.</param>
    /// <param name="expectedSign">The expected comparison sign.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(long.MinValue, double.NegativeInfinity, 1)]
    [Arguments(long.MaxValue, double.PositiveInfinity, -1)]
    [Arguments(long.MinValue, -9_223_372_036_854_777_856.0, 1)]
    [Arguments(long.MinValue, -9_223_372_036_854_775_808.0, 0)]
    [Arguments(long.MinValue + 1, -9_223_372_036_854_775_808.0, 1)]
    [Arguments(long.MaxValue, 9_223_372_036_854_775_808.0, -1)]
    [Arguments(long.MaxValue, 9_223_372_036_854_774_784.0, 1)]
    [Arguments(9_223_372_036_854_774_784L, 9_223_372_036_854_774_784.0, 0)]
    [Arguments(9_007_199_254_740_991L, 9_007_199_254_740_992.0, -1)]
    [Arguments(9_007_199_254_740_992L, 9_007_199_254_740_992.0, 0)]
    [Arguments(9_007_199_254_740_993L, 9_007_199_254_740_992.0, 1)]
    [Arguments(-9_007_199_254_740_993L, -9_007_199_254_740_992.0, -1)]
    [Arguments(-9_007_199_254_740_992L, -9_007_199_254_740_992.0, 0)]
    [Arguments(-9_007_199_254_740_991L, -9_007_199_254_740_992.0, 1)]
    [Arguments(-2L, -1.5, -1)]
    [Arguments(-1L, -1.5, 1)]
    [Arguments(0L, -0.5, 1)]
    [Arguments(0L, -0.0, 0)]
    [Arguments(0L, 0.5, -1)]
    [Arguments(1L, 1.5, -1)]
    [Arguments(2L, 1.5, 1)]
    public async Task Compare_NonNanReal_ReturnsExactOrderingSign(long integer, double real, int expectedSign) =>
        await Assert.That(Math.Sign(SqliteSeekNumber.Compare(integer, real))).IsEqualTo(expectedSign);
}
