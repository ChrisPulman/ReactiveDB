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
        ExactDecimal exact => Integral(exact, 1),
        long or ulong or Int128 or UInt128 or BigInteger => value,
        _ => Math.Ceiling(SqlFinite.Number(value, false)),
    };

    /// <summary>Rounds toward negative infinity.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Largest integral value at most as large as the input.</returns>
    internal static object Floor(object value) => value switch
    {
        float single => (object)MathF.Floor(single),
        decimal exact => decimal.Floor(exact),
        ExactDecimal exact => Integral(exact, -1),
        long or ulong or Int128 or UInt128 or BigInteger => value,
        _ => Math.Floor(SqlFinite.Number(value, false)),
    };

    /// <summary>Rounds away from zero to an even integer without halving subnormal inputs.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Even result with the original sign.</returns>
    internal static object Even(object value)
    {
        if (value is long signed)
        {
            return (signed & 1) == 0 ? value : checked(signed + Math.Sign(signed));
        }

        if (value is ulong positive)
        {
            return (positive & 1) == 0 ? value : checked(positive + 1);
        }

        if (value is Int128 wide)
        {
            return Int128.IsEvenInteger(wide) ? value : checked(wide + Int128.Sign(wide));
        }

        return value is decimal fixedPoint ? EvenDecimal(fixedPoint) : EvenExtended(value);
    }

    /// <summary>Classifies positive and negative values, returning zero for zeros and NaNs.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Shared signed byte.</returns>
    internal static object Sign(object value) => (value switch
    {
        ExactDecimal exact => Int128.Sign(exact.Coefficient),
        UInt128 unsigned => unsigned == UInt128.Zero ? 0 : 1,
        BigInteger integer => integer.Sign,
        _ => SqlFinite.Number(value, false),
    }) switch
    {
        > 0 => Positive,
        < 0 => Negative,
        _ => Zero,
    };

    /// <summary>Rounds away from zero in decimal arithmetic, promoting a carry beyond the CLR range.</summary>
    /// <param name="value">Fixed point input.</param>
    /// <returns>Integral decimal.</returns>
    private static object EvenDecimal(decimal value)
    {
        var integral = value < 0 ? decimal.Floor(value) : decimal.Ceiling(value);
        if (integral is decimal.MaxValue or decimal.MinValue)
        {
            return SqlExactDecimal.CheckedBox((BigInteger)integral + decimal.Sign(integral), 0);
        }

        return decimal.IsOddInteger(integral) ? integral + decimal.Sign(integral) : integral;
    }

    /// <summary>Handles extended numeric types and floating point inputs.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Even result.</returns>
    private static object EvenExtended(object value)
    {
        if (value is UInt128 unsigned)
        {
            return UInt128.IsEvenInteger(unsigned) ? unsigned : checked(unsigned + UInt128.One);
        }

        if (value is BigInteger integer)
        {
            return integer.IsEven ? integer : SqlBigNumber.Checked(integer + integer.Sign);
        }

        if (value is ExactDecimal exact)
        {
            var sign = Int128.Sign(exact.Coefficient);
            var whole = Whole(exact, sign);
            return SqlExactDecimal.CheckedBox(whole.IsEven ? whole : whole + sign, 0);
        }

        var number = SqlFinite.Number(value, false);
        var magnitude = Math.Ceiling(Math.Abs(number));
        var result = Math.CopySign(double.IsOddInteger(magnitude) ? magnitude + 1 : magnitude, number);
        return value is float ? (object)(float)result : result;
    }

    /// <summary>Boxes an exact decimal rounded to an integer.</summary>
    /// <param name="value">Exact decimal operand.</param>
    /// <param name="direction">Sign of the rounding direction.</param>
    /// <returns>Boxed value at scale zero.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object Integral(ExactDecimal value, int direction) => SqlExactDecimal.CheckedBox(Whole(value, direction), 0);

    /// <summary>Rounds a coefficient toward the supplied infinity.</summary>
    /// <param name="value">Exact decimal operand.</param>
    /// <param name="direction">Positive or negative direction of rounding.</param>
    /// <returns>Integral coefficient.</returns>
    private static BigInteger Whole(ExactDecimal value, int direction)
    {
        var whole = BigInteger.DivRem(value.Coefficient, SqlExactDecimal.Power(value.Scale), out var remainder);
        return remainder.Sign == direction ? whole + direction : whole;
    }
}
