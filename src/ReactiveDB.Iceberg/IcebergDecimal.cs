// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Represents an Iceberg decimal with a normalized coefficient and scale.</summary>
internal readonly record struct IcebergDecimal
{
    /// <summary>Maximum decimal precision in Iceberg.</summary>
    private const int MaximumScale = 38;

    /// <summary>Base of a decimal coefficient.</summary>
    private const int Radix = 10;

    /// <summary>Exclusive bound checked before conversion to Int128.</summary>
    private static readonly BigInteger WideCoefficientLimit = BigInteger.Pow(Radix, MaximumScale);

    /// <summary>Initializes a new instance of the <see cref="IcebergDecimal"/> struct.</summary>
    /// <param name="coefficient">The validated signed coefficient.</param>
    /// <param name="scale">The validated fractional digit count.</param>
    private IcebergDecimal(Int128 coefficient, int scale)
    {
        while (scale > 0 && coefficient % Radix == 0)
        {
            coefficient /= Radix;
            scale--;
        }

        Coefficient = coefficient;
        Scale = scale;
    }

    /// <summary>Gets the normalized signed coefficient.</summary>
    internal Int128 Coefficient { get; }

    /// <summary>Gets the normalized fractional digit count.</summary>
    internal int Scale { get; }

    /// <summary>Converts a CLR decimal to its canonical Iceberg representation.</summary>
    /// <param name="value">The decimal value.</param>
    /// <returns>The normalized decimal.</returns>
    internal static IcebergDecimal From(decimal value)
    {
        const int wordCount = 4;
        const int highWord = 2;
        const int wordBits = 32;
        Span<int> bits = stackalloc int[wordCount];
        _ = decimal.GetBits(value, bits);
        var coefficient = (Int128)(uint)bits[0] | ((Int128)(uint)bits[1] << wordBits) | ((Int128)(uint)bits[highWord] << (wordBits * highWord));
        return new(decimal.IsNegative(value) ? -coefficient : coefficient, value.Scale);
    }

    /// <summary>Converts an exact decimal to its canonical Iceberg representation.</summary>
    /// <param name="value">The exact decimal value.</param>
    /// <returns>The normalized decimal.</returns>
    internal static IcebergDecimal From(ExactDecimal value) => new(value.Coefficient, value.Scale);

    /// <summary>Converts an Avro decimal to its canonical Iceberg representation.</summary>
    /// <param name="value">The Avro decimal value.</param>
    /// <returns>The normalized decimal.</returns>
    /// <exception cref="FormatException">The coefficient or scale exceeds Iceberg's decimal limits.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IcebergDecimal From(AvroDecimal value) => From(value.UnscaledValue, value.Scale);

    /// <summary>Converts an ORC decimal to its canonical Iceberg representation.</summary>
    /// <param name="value">The ORC decimal value.</param>
    /// <returns>The normalized decimal.</returns>
    /// <exception cref="FormatException">The coefficient or scale exceeds Iceberg's decimal limits.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IcebergDecimal From(OrcDecimal value) => From(value.UnscaledValue, value.Scale);

    /// <summary>Validates a wide coefficient before converting it to the bounded representation.</summary>
    /// <param name="coefficient">The signed unscaled integer.</param>
    /// <param name="scale">The fractional digit count.</param>
    /// <returns>The normalized decimal.</returns>
    /// <exception cref="FormatException">The coefficient or scale exceeds Iceberg's decimal limits.</exception>
    private static IcebergDecimal From(BigInteger coefficient, int scale)
    {
        if (scale is < 0 or > MaximumScale || coefficient <= -WideCoefficientLimit || coefficient >= WideCoefficientLimit)
        {
            throw new FormatException("Iceberg decimals require at most 38 unscaled digits and a scale from 0 through 38.");
        }

        return new((Int128)coefficient, scale);
    }
}
