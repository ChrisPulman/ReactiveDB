// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Holds a running product without boxing intermediate values.</summary>
internal sealed class SqlProduct
{
    /// <summary>Gets the product of all accepted inputs.</summary>
    internal double Value { get; private set; } = 1;

    /// <summary>Multiplies a nonempty progression until the magnitude reaches zero or infinity.</summary>
    /// <param name="start">First term.</param>
    /// <param name="step">Nonzero step.</param>
    /// <param name="count">Number of terms.</param>
    /// <returns>Product with the sign of all negative factors.</returns>
    internal static double Series(long start, long step, Int128 count)
    {
        var stride = Int128.Abs(step);
        var least = step > 0 ? start : start + ((count - 1) * step);
        var negative = Int128.Clamp((stride - 1 - least) / stride, 0, count);
        double magnitude = 1;
        var current = (Int128)start;
        for (Int128 i = 0; i < count && double.IsNormal(magnitude); i++)
        {
            magnitude *= Math.Abs((double)(long)current);
            current += step;
        }

        // A zero reached after overflow produces NaN, just as in a streamed reduction.
        if (double.IsInfinity(magnitude) && negative < count && least + (negative * stride) == 0)
        {
            return double.NaN;
        }

        return Int128.IsOddInteger(negative) ? -magnitude : magnitude;
    }

    /// <summary>Multiplies the current product by a non-null operand.</summary>
    /// <param name="value">Accepted input.</param>
    internal void Multiply(object value) => Value *= SqlWideMath.ToDouble(value);
}
