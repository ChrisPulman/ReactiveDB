// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Accumulates finite values outside the decimal domain in units of the least binary64 subnormal.</summary>
internal record struct SqlFloatingTail
{
    /// <summary>Exponent of the smallest binary64 unit.</summary>
    internal const int MinimumExponent = -1074;

    /// <summary>Net contribution in subnormal units.</summary>
    private BigInteger _units;

    /// <summary>Contributing lanes still present in the frame.</summary>
    private long _count;

    /// <summary>Gets whether a floating result is needed.</summary>
    internal readonly bool HasValue => _count > 0;

    /// <summary>Restores contributions captured by <see cref="Save"/>.</summary>
    /// <param name="cells">Captured cells.</param>
    /// <returns>Equivalent accumulator.</returns>
    internal static SqlFloatingTail Load(ReadOnlySpan<object?> cells) => new() { _units = (BigInteger)cells[0]!, _count = (long)cells[1]! };

    /// <summary>Decomposes a finite double into a signed integer and a power of two.</summary>
    /// <param name="value">Finite input.</param>
    /// <returns>Significand and exponent.</returns>
    internal static (BigInteger Value, int Exponent) Components(double value)
    {
        const int fractionBits = 52;
        const int bias = 1075;
        const int exponentMask = 2047;
        var bits = BitConverter.DoubleToUInt64Bits(value);
        var exponent = (int)((bits >> fractionBits) & exponentMask);
        var fraction = bits & ((1UL << fractionBits) - 1);
        var magnitude = exponent == 0 ? fraction : fraction | (1UL << fractionBits);
        var signed = new BigInteger(magnitude);
        return (double.IsNegative(value) ? -signed : signed, exponent == 0 ? MinimumExponent : exponent - bias);
    }

    /// <summary>Captures the exact state for transient storage.</summary>
    /// <returns>Subnormal units and contribution count.</returns>
    internal readonly object?[] Save() => [_units, _count];

    /// <summary>Adds a value outside decimal range or precision.</summary>
    /// <param name="value">Input component.</param>
    /// <param name="remove">Whether to undo a contribution.</param>
    /// <returns>Whether the ordinary accumulator should skip this value.</returns>
    internal bool TryAdd(double value, bool remove)
    {
        if (!double.IsFinite(value) || (Math.Abs(value) < (double)decimal.MaxValue && !Tiny(value)))
        {
            return false;
        }

        var units = Units(value);
        _units += remove ? -units : units;
        _count += remove ? -1 : 1;
        return true;
    }

    /// <summary>Accumulates a finite value whose decimal total left the decimal range.</summary>
    /// <param name="value">Finite value.</param>
    /// <param name="remove">Whether the value leaves a window frame.</param>
    internal void Spill(double value, bool remove)
    {
        var units = Units(value);
        _units += remove ? -units : units;
        _count++;
    }

    /// <summary>Combines independent segments.</summary>
    /// <param name="other">Second segment.</param>
    internal void Merge(SqlFloatingTail other)
    {
        _units += other._units;
        _count += other._count;
    }

    /// <summary>Combines the two domains before rounding a sum or average.</summary>
    /// <param name="ordinary">Exact ordinary subtotal, which can cancel digits of the tail.</param>
    /// <param name="count">Divisor for an average.</param>
    /// <returns>Rounded aggregate.</returns>
    internal readonly double Total(object ordinary, long count = 1)
    {
        var (coefficient, scale) = SqlExactDecimal.Parts(ordinary);
        var power = SqlExactDecimal.Power(scale);
        return SqlIntegerRatio.Divide((_units * power) + (coefficient << -MinimumExponent), (count * power) << -MinimumExponent);
    }

    /// <summary>Recognizes nonzero values below the smallest CLR decimal.</summary>
    /// <param name="value">Finite input.</param>
    /// <returns>Whether a decimal subtotal would lose the value.</returns>
    private static bool Tiny(double value)
    {
        const double quantum = 1e-28;
        return Math.Abs(value) is > 0 and < quantum;
    }

    /// <summary>Expresses a finite double in common units.</summary>
    /// <param name="value">Contribution.</param>
    /// <returns>Integer multiple of the smallest unit.</returns>
    private static BigInteger Units(double value)
    {
        var (mantissa, exponent) = Components(value);
        return mantissa << (exponent - MinimumExponent);
    }
}
