// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact numeric dimension parsing without text or Boolean coercion.</summary>
public sealed class ListDimensionsIndexTests
{
    /// <summary>Highest accepted dimension.</summary>
    private const int Maximum = 256;

    /// <summary>First rejected positive dimension.</summary>
    private const int TooLarge = Maximum + 1;

    /// <summary>Fractional input.</summary>
    private const double Fraction = 1.5;

    /// <summary>Accepts every supported numeric CLR carrier at the lower boundary.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExactNumericCarriers()
    {
        object[] inputs = [(sbyte)1, (byte)1, (short)1, (ushort)1, 1, 1U, 1L, 1UL, (Int128)1, (UInt128)1, BigInteger.One, 1F, 1D, 1M, ExactDecimal.Parse("1.000")];
        foreach (var input in inputs)
        {
            await Assert.That(SqlDimensionIndex.Parse(input)).IsEqualTo(1);
        }

        object[] upper = [(short)Maximum, (ushort)Maximum, Maximum, (uint)Maximum, (long)Maximum, (ulong)Maximum,
            (Int128)Maximum, (UInt128)Maximum, new BigInteger(Maximum), (float)Maximum, (double)Maximum, (decimal)Maximum, ExactDecimal.Parse("256.00")];
        foreach (var input in upper)
        {
            await Assert.That(SqlDimensionIndex.Parse(input)).IsEqualTo(Maximum);
        }
    }

    /// <summary>Rejects unsupported, fractional and out-of-range operands uniformly.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidOperands()
    {
        object?[] inputs = [null, true, false, "1", '1', new object(), 0, -1, TooLarge, long.MinValue, ulong.MaxValue,
            Int128.MinValue, UInt128.MaxValue, BigInteger.One << Maximum, Fraction, (float)Fraction, (decimal)Fraction,
            ExactDecimal.Parse("1.01"), double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            float.NaN, float.PositiveInfinity, float.NegativeInfinity, double.Epsilon, double.MaxValue, decimal.MaxValue];
        foreach (var input in inputs)
        {
            await Assert.That(() => SqlDimensionIndex.Parse(input)).Throws<FormatException>();
        }
    }
}
