// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE boundary behavior through SQL scalar functions.</summary>
public sealed class NumericFloatBoundaryTests
{
    /// <summary>Sign result column.</summary>
    private const string SignColumn = "sign";

    /// <summary>Checks FLOAT neighbors and the target sign when zero operands compare equal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NextAfterFloatBoundaries()
    {
        var negativeZero = BitConverter.Int32BitsToSingle(int.MinValue);
        (float Start, float Target, float Expected)[] cases =
        [
            (0F, negativeZero, negativeZero), (negativeZero, 0F, 0F),
            (negativeZero, 1F, float.Epsilon), (0F, -1F, -float.Epsilon),
            (float.Epsilon, 0F, 0F), (-float.Epsilon, 0F, negativeZero),
            (float.MaxValue, float.PositiveInfinity, float.PositiveInfinity),
            (float.NegativeInfinity, 0F, float.MinValue),
            (1F, 0F, float.BitDecrement(1F)),
        ];
        var columns = new Dictionary<string, Func<(float Start, float Target, float Expected), object?>> { ["a"] = static item => item.Start, ["b"] = static item => item.Target };
        var rows = await cases.ToAsyncEnumerable().QuerySql("SELECT nextafter(a,b) AS value, signbit(nextafter(a,b)) AS sign FROM inputs", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(cases.Length);
        for (var index = 0; index < cases.Length; index++)
        {
            var actual = (float)rows[index]["value"]!;
            var expected = cases[index].Expected;
            await Assert.That(BitConverter.SingleToInt32Bits(actual)).IsEqualTo(BitConverter.SingleToInt32Bits(expected));
            await Assert.That(rows[index][SignColumn]).IsEqualTo(float.IsNegative(expected));
        }
    }

    /// <summary>Checks DOUBLE neighbors, infinities and unordered NaN operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NextAfterDoubleBoundaries()
    {
        var negativeZero = BitConverter.Int64BitsToDouble(long.MinValue);
        (double Start, double Target, double Expected)[] cases =
        [
            (0D, negativeZero, negativeZero), (negativeZero, 0D, 0D),
            (negativeZero, 1D, double.Epsilon), (0D, -1D, -double.Epsilon),
            (double.Epsilon, 0D, 0D), (-double.Epsilon, 0D, negativeZero),
            (double.MaxValue, double.PositiveInfinity, double.PositiveInfinity),
            (double.NegativeInfinity, 0D, double.MinValue),
            (double.NaN, 1D, double.NaN), (1D, double.NaN, double.NaN),
        ];
        var columns = new Dictionary<string, Func<(double Start, double Target, double Expected), object?>> { ["a"] = static item => item.Start, ["b"] = static item => item.Target };
        var rows = await cases.ToAsyncEnumerable().QuerySql("SELECT nextafter(a,b) AS value, signbit(nextafter(a,b)) AS sign FROM inputs", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(cases.Length);
        for (var index = 0; index < cases.Length; index++)
        {
            var actual = (double)rows[index]["value"]!;
            var expected = cases[index].Expected;
            if (double.IsNaN(expected))
            {
                await Assert.That(double.IsNaN(actual)).IsTrue();
            }
            else
            {
                await Assert.That(BitConverter.DoubleToInt64Bits(actual)).IsEqualTo(BitConverter.DoubleToInt64Bits(expected));
                await Assert.That(rows[index][SignColumn]).IsEqualTo(double.IsNegative(expected));
            }
        }
    }

    /// <summary>Checks signbit on FLOAT and DOUBLE zeros, infinities and signed NaNs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SignBitUsesRepresentedSign()
    {
        const int floatNan = 0x7fc00000;
        const long doubleNan = 0x7ff8000000000000;
        (object Value, bool Negative)[] cases =
        [
            (0F, false), (BitConverter.Int32BitsToSingle(int.MinValue), true),
            (float.PositiveInfinity, false), (float.NegativeInfinity, true),
            (BitConverter.Int32BitsToSingle(floatNan), false), (BitConverter.Int32BitsToSingle(floatNan | int.MinValue), true),
            (0D, false), (BitConverter.Int64BitsToDouble(long.MinValue), true),
            (double.PositiveInfinity, false), (double.NegativeInfinity, true),
            (BitConverter.Int64BitsToDouble(doubleNan), false), (BitConverter.Int64BitsToDouble(doubleNan | long.MinValue), true),
        ];
        var columns = new Dictionary<string, Func<(object Value, bool Negative), object?>> { ["v"] = static item => item.Value };
        var rows = await cases.ToAsyncEnumerable().QuerySql("SELECT signbit(v) AS sign FROM inputs", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(cases.Length);
        for (var index = 0; index < cases.Length; index++)
        {
            await Assert.That(rows[index][SignColumn]).IsEqualTo(cases[index].Negative);
        }
    }

    /// <summary>Preserves the quadrant and sign for all four signed-zero pairs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Atan2SignedZeroQuadrants()
    {
        var negativeZero = BitConverter.Int64BitsToDouble(long.MinValue);
        (double Y, double X, double Expected)[] cases =
        [
            (0D, 0D, 0D), (negativeZero, 0D, negativeZero),
            (0D, negativeZero, Math.PI), (negativeZero, negativeZero, -Math.PI),
        ];
        var columns = new Dictionary<string, Func<(double Y, double X, double Expected), object?>> { ["y"] = static item => item.Y, ["x"] = static item => item.X };
        var rows = await cases.ToAsyncEnumerable().QuerySql("SELECT atan2(y,x) AS angle FROM inputs", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(cases.Length);
        for (var index = 0; index < cases.Length; index++)
        {
            var actual = (double)rows[index]["angle"]!;
            await Assert.That(BitConverter.DoubleToInt64Bits(actual)).IsEqualTo(BitConverter.DoubleToInt64Bits(cases[index].Expected));
        }
    }
}
