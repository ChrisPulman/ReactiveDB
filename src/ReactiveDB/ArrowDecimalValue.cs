// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Represents an exact decimal as an integer coefficient and signed decimal scale.</summary>
/// <param name="Coefficient">The unscaled integer coefficient.</param>
/// <param name="Scale">The scale, so the value is the coefficient multiplied by ten raised to the negative scale.</param>
[DebuggerDisplay("Coefficient = {Coefficient}, Scale = {Scale}")]
public readonly record struct ArrowDecimalValue(BigInteger Coefficient, int Scale)
{
    /// <summary>Creates an exact Arrow decimal value, preserving the decimal scale.</summary>
    /// <param name="value">The decimal value to convert.</param>
    /// <returns>The coefficient and scale encoded by <paramref name="value"/>.</returns>
    public static ArrowDecimalValue FromDecimal(decimal value)
    {
        const int DecimalPartCount = 4;
        const int LowPartIndex = 0;
        const int MiddlePartIndex = 1;
        const int HighPartIndex = 2;
        const int FlagsPartIndex = 3;
        const int BitsPerPart = 32;
        const int ScaleShift = 16;
        const uint ScaleMask = 0xff;
        const uint SignMask = 0x80000000;

        Span<int> parts = stackalloc int[DecimalPartCount];
        _ = decimal.GetBits(value, parts);
        var coefficient = new BigInteger(unchecked((uint)parts[LowPartIndex]))
            | (new BigInteger(unchecked((uint)parts[MiddlePartIndex])) << BitsPerPart)
            | (new BigInteger(unchecked((uint)parts[HighPartIndex])) << (BitsPerPart * HighPartIndex));
        var flags = unchecked((uint)parts[FlagsPartIndex]);
        if ((flags & SignMask) != 0)
        {
            coefficient = -coefficient;
        }

        return new(coefficient, (int)((flags >> ScaleShift) & ScaleMask));
    }
}
