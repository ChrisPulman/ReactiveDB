// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Describes the precision, scale, and storage width of an Arrow decimal.</summary>
[DebuggerDisplay("Precision = {Precision}, Scale = {Scale}, BitWidth = {BitWidth}")]
public sealed record ArrowDecimalType
{
    /// <summary>The storage width for a decimal32.</summary>
    private const int Decimal32Width = 32;

    /// <summary>The storage width for a decimal64.</summary>
    private const int Decimal64Width = 64;

    /// <summary>The storage width for a decimal128.</summary>
    private const int Decimal128Width = 128;

    /// <summary>The storage width for a decimal256.</summary>
    private const int Decimal256Width = 256;

    /// <summary>The maximum precision of a decimal32.</summary>
    private const int Decimal32Precision = 9;

    /// <summary>The maximum precision of a decimal64.</summary>
    private const int Decimal64Precision = 18;

    /// <summary>The maximum precision of a decimal128.</summary>
    private const int Decimal128Precision = 38;

    /// <summary>The maximum supported decimal precision.</summary>
    private const int MaximumPrecision = 76;

    /// <summary>The exclusive coefficient magnitude limit for each precision.</summary>
    private static readonly BigInteger[] PrecisionLimits = CreatePrecisionLimits();

    /// <summary>Initializes a new instance of the <see cref="ArrowDecimalType"/> class with 128-bit storage.</summary>
    /// <param name="precision">The maximum number of decimal digits in the coefficient.</param>
    /// <param name="scale">The signed decimal scale.</param>
    /// <exception cref="ArgumentOutOfRangeException">The precision exceeds its supported range.</exception>
    public ArrowDecimalType(int precision, int scale)
        : this(precision, scale, Decimal128Width)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ArrowDecimalType"/> class.</summary>
    /// <param name="precision">The maximum number of decimal digits in the coefficient.</param>
    /// <param name="scale">The signed decimal scale.</param>
    /// <param name="bitWidth">The storage width: 32, 64, 128, or 256 bits.</param>
    /// <exception cref="ArgumentOutOfRangeException">The width is unsupported or precision exceeds its supported range.</exception>
    public ArrowDecimalType(int precision, int scale, int bitWidth)
    {
        var maximumPrecision = bitWidth switch
        {
            Decimal32Width => Decimal32Precision,
            Decimal64Width => Decimal64Precision,
            Decimal128Width => Decimal128Precision,
            Decimal256Width => MaximumPrecision,
            _ => throw new ArgumentOutOfRangeException(nameof(bitWidth), bitWidth, "The decimal storage width must be 32, 64, 128, or 256 bits."),
        };

        if (precision < 1 || precision > maximumPrecision)
        {
            throw new ArgumentOutOfRangeException(nameof(precision), precision, $"Precision must be between 1 and {maximumPrecision} for this storage width.");
        }

        Precision = precision;
        Scale = scale;
        BitWidth = bitWidth;
    }

    /// <summary>Gets the maximum number of decimal digits in the coefficient.</summary>
    public int Precision { get; }

    /// <summary>Gets the signed decimal scale.</summary>
    public int Scale { get; }

    /// <summary>Gets the storage width in bits.</summary>
    public int BitWidth { get; }

    /// <summary>Determines whether a coefficient fits within this decimal precision.</summary>
    /// <param name="coefficient">The unscaled integer coefficient.</param>
    /// <returns>Whether the coefficient magnitude is less than ten raised to the precision.</returns>
    internal bool Fits(BigInteger coefficient) => BigInteger.Abs(coefficient) < PrecisionLimits[Precision];

    /// <summary>Creates the cached exclusive magnitude limit for every precision.</summary>
    /// <returns>The powers of ten indexed by decimal precision.</returns>
    private static BigInteger[] CreatePrecisionLimits()
    {
        const int DecimalRadix = 10;
        var limits = new BigInteger[MaximumPrecision + 1];
        limits[0] = BigInteger.One;
        for (var precision = 1; precision < limits.Length; precision++)
        {
            limits[precision] = limits[precision - 1] * DecimalRadix;
        }

        return limits;
    }
}
