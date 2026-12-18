// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Exact decimal coefficient accumulation with final midpoint-even rounding.</summary>
internal sealed class SqlDecimalAverage
{
    /// <summary>Normalized function name.</summary>
    internal const string Name = "DECIMAL_AVERAGE";

    /// <summary>Number of bits per coefficient limb.</summary>
    private const int LimbBits = 32;

    /// <summary>Coefficient high limb position.</summary>
    private const int HighShift = 64;

    /// <summary>Decimal radix.</summary>
    private const int Radix = 10;

    /// <summary>Midpoint remainder multiplier.</summary>
    private const int Twice = 2;

    /// <summary>Decimal scale bit position.</summary>
    private const int ScaleShift = 16;

    /// <summary>Small exact sum.</summary>
    private Int128 _sum;

    /// <summary>Promoted exact sum.</summary>
    private BigInteger? _wide;

    /// <summary>Whether the input scale has been initialized.</summary>
    private bool _initialized;

    /// <summary>Largest observed decimal scale.</summary>
    private byte _scale;

    /// <summary>Adds a decimal observation.</summary>
    /// <param name="value">Non-null decimal input.</param>
    /// <exception cref="ArgumentException">Input is not decimal.</exception>
    internal void Add(object value)
    {
        if (value is not decimal number)
        {
            throw new ArgumentException("decimal_average requires DECIMAL input.", nameof(value));
        }

        Span<int> bits = stackalloc int[4];
        _ = decimal.GetBits(number, bits);
        var scale = (byte)(bits[3] >> ScaleShift);
        var coefficient = ((Int128)(uint)bits[2] << HighShift) | ((Int128)(uint)bits[1] << LimbBits) | (uint)bits[0];
        if (number < 0)
        {
            coefficient = -coefficient;
        }

        AddCoefficient(coefficient, scale);
    }

    /// <summary>Adds an exact coefficient at a specified scale.</summary>
    /// <param name="coefficient">Signed coefficient.</param>
    /// <param name="scale">Decimal scale.</param>
    internal void AddCoefficient(Int128 coefficient, byte scale)
    {
        if (!_initialized)
        {
            _scale = scale;
            _initialized = true;
        }

        if (scale != _scale)
        {
            var next = Math.Max(scale, _scale);
            _wide = ((_wide ?? (BigInteger)_sum) * BigInteger.Pow(Radix, next - _scale))
                + ((BigInteger)coefficient * BigInteger.Pow(Radix, next - scale));
            _scale = next;
        }
        else if (_wide is { } wide)
        {
            _wide = wide + (BigInteger)coefficient;
        }
        else
        {
            try
            {
                _sum = checked(_sum + coefficient);
            }
            catch (OverflowException)
            {
                _wide = (BigInteger)_sum + (BigInteger)coefficient;
            }
        }
    }

    /// <summary>Divides once and restores the input scale.</summary>
    /// <param name="count">Positive non-null observation count.</param>
    /// <returns>Rounded decimal average.</returns>
    internal decimal Result(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var sum = _wide ?? (BigInteger)_sum;
        var quotient = BigInteger.DivRem(sum, count, out var remainder);
        var comparison = (BigInteger.Abs(remainder) * Twice).CompareTo(count);
        if (comparison > 0 || (comparison == 0 && !quotient.IsEven))
        {
            quotient += sum.Sign;
        }

        var magnitude = BigInteger.Abs(quotient);
        return new(
            unchecked((int)(uint)(magnitude & uint.MaxValue)),
            unchecked((int)(uint)((magnitude >> LimbBits) & uint.MaxValue)),
            unchecked((int)(uint)(magnitude >> HighShift)),
            quotient.Sign < 0,
            _scale);
    }
}
