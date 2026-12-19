// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>An exact SQL DECIMAL value with up to 38 digits, including values that <see cref="decimal"/> cannot hold.</summary>
/// <remarks>Equality compares the coefficient and scale, so 1.0 and 1.00 are different values.</remarks>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public readonly record struct ExactDecimal
{
    /// <summary>Initializes a new instance of the <see cref="ExactDecimal"/> struct.</summary>
    /// <param name="coefficient">The signed unscaled value, with a magnitude below 10^38.</param>
    /// <param name="scale">The number of fractional digits, from 0 through 38.</param>
    /// <exception cref="ArgumentOutOfRangeException">The scale or coefficient is outside the supported range.</exception>
    public ExactDecimal(Int128 coefficient, int scale)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(scale);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(scale, SqlExactDecimal.MaximumPrecision);
        if (Int128.Abs(coefficient) >= SqlExactDecimal.CoefficientLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(coefficient), "The coefficient must have at most 38 digits.");
        }

        Coefficient = coefficient;
        Scale = scale;
    }

    /// <summary>Gets the largest supported number of digits, which is 38.</summary>
    public static int MaximumPrecision => SqlExactDecimal.MaximumPrecision;

    /// <summary>Gets the signed unscaled value. The value equals Coefficient × 10^-Scale.</summary>
    public Int128 Coefficient { get; }

    /// <summary>Gets the number of fractional digits.</summary>
    public int Scale { get; }

    /// <summary>Gets the smallest DECIMAL precision that holds this value at its scale.</summary>
    public int Precision => Math.Max(Scale, SqlExactDecimal.CountDigits(Coefficient));

    /// <summary>Gets the smallest declaration that retains all digits and scale.</summary>
    internal string Declaration => string.Create(CultureInfo.InvariantCulture, $"DECIMAL({Precision},{Scale})");

    /// <summary>Converts a CLR decimal without changing its digits or scale.</summary>
    /// <param name="value">The decimal to convert.</param>
    public static explicit operator ExactDecimal(decimal value) => FromDecimal(value);

    /// <summary>Converts to a CLR decimal, dropping only trailing fractional zeros.</summary>
    /// <param name="value">The value to convert.</param>
    /// <exception cref="OverflowException">The value cannot be held exactly by <see cref="decimal"/>.</exception>
    public static explicit operator decimal(ExactDecimal value) => value.ToDecimal();

    /// <summary>Converts a CLR decimal without changing its digits or scale.</summary>
    /// <param name="value">The decimal to convert.</param>
    /// <returns>The exact value.</returns>
    public static ExactDecimal FromDecimal(decimal value)
    {
        var (coefficient, scale) = SqlExactDecimal.Parts(value);
        return new((Int128)coefficient, scale);
    }

    /// <summary>Parses invariant decimal text, such as <c>-12.50</c> or <c>1.25E3</c>, without rounding.</summary>
    /// <param name="s">The text to parse.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text is invalid or needs more than 38 digits or a scale above 38.</exception>
    public static ExactDecimal Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return TryParse(s, out var value) ? value : throw new FormatException("Invalid or out-of-range exact decimal text.");
    }

    /// <summary>Tries to parse invariant decimal text without rounding.</summary>
    /// <param name="s">The text to parse, or null.</param>
    /// <param name="result">The parsed value, or zero on failure.</param>
    /// <returns>Whether the text was a valid value within 38 digits and scale 38.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, out ExactDecimal result)
    {
        result = default;
        return s is not null && SqlExactDecimal.TryCreate(s, out result);
    }

    /// <summary>Converts to a CLR decimal, dropping only trailing fractional zeros.</summary>
    /// <returns>The equal decimal.</returns>
    /// <exception cref="OverflowException">The value cannot be held exactly by <see cref="decimal"/>.</exception>
    public decimal ToDecimal() =>
        SqlExactDecimal.Narrow(Coefficient, Scale)
        ?? throw new OverflowException(string.Create(CultureInfo.InvariantCulture, $"The value {this} cannot be represented exactly as a decimal."));

    /// <summary>Formats the exact digits with invariant culture.</summary>
    /// <returns>The value with exactly <see cref="Scale"/> fractional digits.</returns>
    public override string ToString()
    {
        var digits = Int128.Abs(Coefficient).ToString(CultureInfo.InvariantCulture);
        if (Scale != 0)
        {
            digits = digits.PadLeft(Scale + 1, '0').Insert(Math.Max(1, digits.Length - Scale), ".");
        }

        return Coefficient < 0 ? $"-{digits}" : digits;
    }

    /// <summary>Converts to approximate binary floating point.</summary>
    /// <returns>Nearest binary floating point value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal double ToDouble() => double.Parse(ToString(), CultureInfo.InvariantCulture);
}
