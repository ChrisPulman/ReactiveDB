// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized double group keys against scalar key semantics.</summary>
public sealed class SqlVectorizedDoubleKeyTests
{
    /// <summary>A quiet NaN with a nonzero payload.</summary>
    private const long QuietNanPayload = 0x7ff8000000000001;

    /// <summary>A different, negative quiet NaN payload.</summary>
    private const long NegativeNanPayload = -2_251_799_813_685_182L;

    /// <summary>A signaling NaN payload.</summary>
    private const long SignalingNanPayload = 0x7ff0000000000001;

    /// <summary>Negative zero's distinct representation.</summary>
    private const long NegativeZero = long.MinValue;

    /// <summary>A decimal fraction with adjacent binary values near the minimum decimal scale.</summary>
    private const double DecimalTie = 1E-28D;

    /// <summary>A finite magnitude well outside the decimal range.</summary>
    private const double Huge = 1E100D;

    /// <summary>Every pair agrees with scalar grouping and equal values have equal hashes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RawDoubleBitsMatchScalarKeys()
    {
        const double tenth = 0.1D;
        const double decimalLimit = (double)decimal.MaxValue;
        long?[] keys =
        [
            null,
            0,
            NegativeZero,
            BitConverter.DoubleToInt64Bits(double.Epsilon),
            BitConverter.DoubleToInt64Bits(-double.Epsilon),
            BitConverter.DoubleToInt64Bits(1D),
            BitConverter.DoubleToInt64Bits(-1D),
            BitConverter.DoubleToInt64Bits(double.BitIncrement(1D)),
            BitConverter.DoubleToInt64Bits(tenth),
            BitConverter.DoubleToInt64Bits(double.BitIncrement(tenth)),
            BitConverter.DoubleToInt64Bits(DecimalTie),
            BitConverter.DoubleToInt64Bits(double.BitIncrement(DecimalTie)),
            BitConverter.DoubleToInt64Bits(double.BitDecrement(DecimalTie)),
            BitConverter.DoubleToInt64Bits(decimalLimit),
            BitConverter.DoubleToInt64Bits(double.BitIncrement(decimalLimit)),
            BitConverter.DoubleToInt64Bits(double.BitDecrement(decimalLimit)),
            BitConverter.DoubleToInt64Bits(-decimalLimit),
            BitConverter.DoubleToInt64Bits(double.BitIncrement(-decimalLimit)),
            BitConverter.DoubleToInt64Bits(double.BitDecrement(-decimalLimit)),
            BitConverter.DoubleToInt64Bits(Huge),
            BitConverter.DoubleToInt64Bits(-Huge),
            BitConverter.DoubleToInt64Bits(double.MaxValue),
            BitConverter.DoubleToInt64Bits(double.MinValue),
            BitConverter.DoubleToInt64Bits(double.PositiveInfinity),
            BitConverter.DoubleToInt64Bits(double.NegativeInfinity),
            BitConverter.DoubleToInt64Bits(double.NaN),
            QuietNanPayload,
            NegativeNanPayload,
            SignalingNanPayload,
        ];

        foreach (var first in keys)
        {
            foreach (var second in keys)
            {
                object? left = first.HasValue ? BitConverter.Int64BitsToDouble(first.Value) : null;
                object? right = second.HasValue ? BitConverter.Int64BitsToDouble(second.Value) : null;
                var scalarEqual = SqlKeyComparer.Equal(left, right, 0);
                var vectorEqual = SqlDoubleGroupKey.Equal(first, second);
                await Assert.That(vectorEqual).IsEqualTo(scalarEqual);
                if (scalarEqual)
                {
                    await Assert.That(SqlDoubleGroupKey.Hash(first)).IsEqualTo(SqlDoubleGroupKey.Hash(second));
                }
            }
        }
    }

    /// <summary>Confirms the matrix exercises normalization beyond identical binary representations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NormalizedKeysShareHashes()
    {
        var fraction = BitConverter.DoubleToInt64Bits(DecimalTie);
        var adjacent = BitConverter.DoubleToInt64Bits(double.BitIncrement(DecimalTie));
        await Assert.That(fraction).IsNotEqualTo(adjacent);
        await Assert.That(SqlDoubleGroupKey.Equal(fraction, adjacent)).IsTrue();
        await Assert.That(SqlDoubleGroupKey.Hash(fraction)).IsEqualTo(SqlDoubleGroupKey.Hash(adjacent));
        await Assert.That(SqlDoubleGroupKey.Equal(0, NegativeZero)).IsTrue();
        await Assert.That(SqlDoubleGroupKey.Hash(0)).IsEqualTo(SqlDoubleGroupKey.Hash(NegativeZero));
        await Assert.That(SqlDoubleGroupKey.Equal(QuietNanPayload, NegativeNanPayload)).IsTrue();
        await Assert.That(SqlDoubleGroupKey.Hash(QuietNanPayload)).IsEqualTo(SqlDoubleGroupKey.Hash(NegativeNanPayload));
        await Assert.That(SqlDoubleGroupKey.Equal(null, null)).IsTrue();
        await Assert.That(SqlDoubleGroupKey.Equal(null, 0)).IsFalse();
    }
}
