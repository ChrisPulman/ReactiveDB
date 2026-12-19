// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Implements numeric functions that round in a fixed direction or inspect the sign.</summary>
internal static class SqlDirectional
{
    /// <summary>Shared boxed negative sign.</summary>
    private static readonly object Negative = (sbyte)-1;

    /// <summary>Shared boxed zero sign.</summary>
    private static readonly object Zero = (sbyte)0;

    /// <summary>Shared boxed positive sign.</summary>
    private static readonly object Positive = (sbyte)1;

    /// <summary>Rounds toward positive infinity.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Smallest integral value at least as large as the input.</returns>
    internal static object Ceiling(object value) => value switch
    {
        float single => (object)MathF.Ceiling(single),
        decimal exact => decimal.Ceiling(exact),
        SqlExactDecimal exact => Integral(exact, 1),
        _ => Math.Ceiling(SqlFinite.Number(value, false)),
    };

    /// <summary>Rounds toward negative infinity.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Largest integral value at most as large as the input.</returns>
    internal static object Floor(object value) => value switch
    {
        float single => (object)MathF.Floor(single),
        decimal exact => decimal.Floor(exact),
        SqlExactDecimal exact => Integral(exact, -1),
        _ => Math.Floor(SqlFinite.Number(value, false)),
    };

    /// <summary>Rounds away from zero to an even integer without halving subnormal inputs.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Even result with the original sign.</returns>
    internal static object Even(object value)
    {
        if (value is SqlExactDecimal exact)
        {
            var sign = Int128.Sign(exact.Coefficient);
            var whole = Whole(exact, sign);
            return SqlExactDecimal.CheckedBox(whole.IsEven ? whole : whole + sign, 0);
        }

        var number = SqlFinite.Number(value, false);
        var magnitude = Math.Ceiling(Math.Abs(number));
        return Math.CopySign(double.IsOddInteger(magnitude) ? magnitude + 1 : magnitude, number);
    }

    /// <summary>Classifies positive and negative values, returning zero for zeros and NaNs.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Shared signed byte.</returns>
    internal static object Sign(object value) => (value is SqlExactDecimal exact ? Int128.Sign(exact.Coefficient) : SqlFinite.Number(value, false)) switch
    {
        > 0 => Positive,
        < 0 => Negative,
        _ => Zero,
    };

    /// <summary>Boxes an exact decimal rounded to an integer.</summary>
    /// <param name="value">Exact decimal operand.</param>
    /// <param name="direction">Sign of the rounding direction.</param>
    /// <returns>Boxed value at scale zero.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object Integral(SqlExactDecimal value, int direction) => SqlExactDecimal.CheckedBox(Whole(value, direction), 0);

    /// <summary>Rounds a coefficient toward the supplied infinity.</summary>
    /// <param name="value">Exact decimal operand.</param>
    /// <param name="direction">Positive or negative direction of rounding.</param>
    /// <returns>Integral coefficient.</returns>
    private static BigInteger Whole(SqlExactDecimal value, int direction)
    {
        var whole = BigInteger.DivRem(value.Coefficient, SqlExactDecimal.Power(value.Scale), out var remainder);
        return remainder.Sign == direction ? whole + direction : whole;
    }
}
