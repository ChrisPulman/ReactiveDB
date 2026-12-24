// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Proves that exact arithmetic fits CLR decimal lanes without rounding.</summary>
/// <param name="Digits">Upper bound on coefficient digits before the decimal point.</param>
/// <param name="Scale">Fractional digits retained by each lane.</param>
/// <param name="Value">Literal operand or a zero at the result scale.</param>
/// <param name="Slot">Dense decimal result slot, negative for a literal.</param>
internal sealed record SqlFixedCalculation(int Digits, int Scale, decimal Value, int Slot)
{
    /// <summary>Gets whether the signed coefficient may exceed a single 64-bit key.</summary>
    internal bool Wide
    {
        get
        {
            const int signedDigits = 18;
            return Digits + Scale > signedDigits;
        }
    }

    /// <summary>Describes a decimal constant without reducing its scale.</summary>
    /// <param name="value">Parsed literal.</param>
    /// <returns>Exact operand dimensions.</returns>
    internal static SqlFixedCalculation Literal(decimal value) =>
        new(ExactDecimal.FromDecimal(value).Precision - value.Scale, value.Scale, value, -1);

    /// <summary>Determines the worst-case width rather than relying on a capped catalog precision.</summary>
    /// <param name="left">Left input.</param>
    /// <param name="right">Right input.</param>
    /// <param name="operation">Exact arithmetic operator.</param>
    /// <param name="slot">Next decimal result slot.</param>
    /// <returns>Bound dimensions or null if a wider coefficient may be needed.</returns>
    internal static SqlFixedCalculation? Bind(in SqlVectorizedPlan.Calculation left, in SqlVectorizedPlan.Calculation right, string operation, int slot)
    {
        var a = Width(left);
        var b = Width(right);
        var first = left.Fixed?.Scale ?? 0;
        var second = right.Fixed?.Scale ?? 0;
        var scale = operation == "*" ? first + second : Math.Max(first, second);
        var digits = operation == "*" ? a + b : Math.Max(a, b) + 1;
        return digits + scale <= SqlExactDecimal.ClrScale ? new(digits, scale, new decimal(0, 0, 0, false, (byte)scale), slot) : null;
    }

    /// <summary>Extracts the signed coefficient without allocating or converting to floating point.</summary>
    /// <param name="value">Result at the common instruction scale.</param>
    /// <param name="low">Whether to read the low word of a split key.</param>
    /// <returns>Signed leading key or nonnegative trailing word.</returns>
    internal long Key(decimal value, bool low)
    {
        const int wordBits = 32;
        const int highShift = 64;
        const int parts = 4;
        Span<int> bits = stackalloc int[parts];
        _ = decimal.GetBits(value, bits);
        var magnitude = ((Int128)(uint)bits[2] << highShift) | ((Int128)(uint)bits[1] << wordBits) | (uint)bits[0];
        var coefficient = bits[3] < 0 ? -magnitude : magnitude;
        if (low)
        {
            return unchecked((uint)coefficient);
        }

        return (long)(Wide ? coefficient >> wordBits : coefficient);
    }

    /// <summary>Bounds integral operands by their full domain, including computed inputs.</summary>
    /// <param name="step">Numeric input.</param>
    /// <returns>Maximum integral digits.</returns>
    private static int Width(in SqlVectorizedPlan.Calculation step)
    {
        const int wide = 19;
        const int ordinary = 10;
        return step.Fixed?.Digits ?? (step.Kind == SqlVectorizedKind.Int64 ? wide : ordinary);
    }
}
