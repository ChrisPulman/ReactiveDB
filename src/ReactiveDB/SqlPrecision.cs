// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Rounds floating, fixed-point and integral values with signed decimal precision.</summary>
internal static class SqlPrecision
{
    /// <summary>Largest power of ten that fits a signed 128-bit integer.</summary>
    private const int MaxPower = 38;

    /// <summary>Divisor for computing the exact midpoint of a power of ten.</summary>
    private const int Halves = 2;

    /// <summary>Exact powers shared by negative decimal and integer precision calculations.</summary>
    private static readonly Int128[] Powers = BuildPowers();

    /// <summary>Binds the rounding policy and optional precision once per expression.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Bound operation or null for another function.</returns>
    /// <exception cref="FormatException">Unsupported arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (!IsRounding(name))
        {
            return SqlTimeWithOffset.Bind(name, args) ?? SqlTryExpression.Bind(name, args) ?? SqlTypeInspection.Bind(name, args);
        }

        var mode = Mode(name);
        const int pair = 2;
        Func<T, object?> read = args.Count switch
        {
            1 when mode != MidpointRounding.ToEven => row => args[0](row) is { } n ? Apply(n, 0, mode) : null,
            pair => row => args[0](row) is { } n && args[1](row) is { } p ? Apply(n, Precision(p), mode) : null,
            _ => throw new FormatException("Invalid numeric precision function arity."),
        };
        var declaration = SqlCast.ScalarDeclaration(args[0]);
        var result = ResultType(declaration, mode);
        return result is null ? SqlProjectionReader<T>.Bind(read, DecimalResult(declaration, mode == MidpointRounding.ToZero)) : SqlDeclaredReader<T>.Bind(read, result);
    }

    /// <summary>Resolves rounding for an operand that is typed only as a projection.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="type">Operand declaration.</param>
    /// <returns>Result declaration, or null for another function or type.</returns>
    internal static string? Rounded(string name, string? type)
    {
        if (!IsRounding(name))
        {
            return null;
        }

        var mode = Mode(name);
        var input = SqlOperatorType.Name(type);
        return ResultType(input, mode) ?? DecimalResult(input, mode == MidpointRounding.ToZero);
    }

    /// <summary>Retains the input scale and allows a carry when rounding can increase the integral width.</summary>
    /// <param name="type">Input declaration.</param>
    /// <param name="preserve">Whether the operation cannot increase the magnitude.</param>
    /// <returns>Fixed point declaration when known.</returns>
    internal static string? DecimalResult(string? type, bool preserve)
    {
        if (type is null || !SqlGetTypeMetadata.IsDecimal(type))
        {
            return null;
        }

        var input = SqlTypeInfo.Describe(type);
        var width = Math.Min(SqlExactDecimal.MaximumPrecision, input.Precision!.Value + 1);
        return preserve ? input.Name : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DECIMAL({width},{input.Scale})");
    }

    /// <summary>Recognizes rounding functions.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <returns>Whether the binder rounds its operand.</returns>
    private static bool IsRounding(string name) => name is "ROUND" or "ROUND_EVEN" or "ROUND_BANKERS" or "ROUNDBANKERS" or "TRUNC";

    /// <summary>Matches the integral promotions used by the rounding operation even for missing inputs.</summary>
    /// <param name="type">Canonical input declaration.</param>
    /// <param name="mode">Selected rounding policy.</param>
    /// <returns>Static result type when independent of precision.</returns>
    private static string? ResultType(string? type, MidpointRounding mode) => type switch
    {
        "UTINYINT" or "USMALLINT" or "UINTEGER" => mode == MidpointRounding.ToZero ? type : "BIGINT",
        "UBIGINT" => mode == MidpointRounding.ToZero ? type : "HUGEINT",
        _ => SqlFinite.IsFloating(type) || SqlIntegerMath.KnownInteger(type) ? type : null,
    };

    /// <summary>Resolves aliases to the requested midpoint rule.</summary>
    /// <param name="name">Validated SQL function.</param>
    /// <returns>Rounding policy shared by every row.</returns>
    private static MidpointRounding Mode(string name) => name switch
    {
        "TRUNC" => MidpointRounding.ToZero,
        "ROUND" => MidpointRounding.AwayFromZero,
        _ => MidpointRounding.ToEven,
    };

    /// <summary>Precomputes bounded scale factors without parsing numeric strings.</summary>
    /// <returns>Exact scale factors.</returns>
    private static Int128[] BuildPowers()
    {
        const int radix = 10;
        var powers = new Int128[MaxPower + 1];
        powers[0] = 1;
        for (var index = 1; index < powers.Length; index++)
        {
            powers[index] = powers[index - 1] * radix;
        }

        return powers;
    }

    /// <summary>Validates an integer precision.</summary>
    /// <param name="value">Precision operand.</param>
    /// <returns>Signed precision.</returns>
    /// <exception cref="FormatException">Invalid precision type.</exception>
    private static int Precision(object value) => value switch
    {
        sbyte n => n,
        byte n => n,
        short n => n,
        ushort n => n,
        int n => n,
        long n => checked((int)n),
        uint n => checked((int)n),
        ulong n => checked((int)n),
        Int128 n => checked((int)n),
        UInt128 n => checked((int)n),
        BigInteger n => checked((int)n),
        _ => throw new FormatException("Precision must be an integer."),
    };

    /// <summary>Applies the selected mode in the operand's numeric domain.</summary>
    /// <param name="value">Number.</param>
    /// <param name="precision">Decimal places.</param>
    /// <param name="mode">Rounding policy.</param>
    /// <returns>Rounded number.</returns>
    /// <exception cref="FormatException">Invalid operand type.</exception>
    private static object Apply(object value, int precision, MidpointRounding mode) => value switch
    {
        double n => (object)Floating(n, precision, mode),
        float n => (float)Floating(n, precision, mode),
        decimal n => Fixed(n, precision, mode),
        ExactDecimal n => SqlDecimalMath.Round(n, precision, mode),
        _ when SqlComparison.IsNumber(value) => RoundInteger(value, precision, mode),
        _ => throw new FormatException("Expected a numeric operand."),
    };

    /// <summary>Resolves unsigned rounding to the preferred lossless signed overload.</summary>
    /// <param name="value">Integral operand.</param>
    /// <param name="precision">Decimal places.</param>
    /// <param name="mode">Rounding policy.</param>
    /// <returns>Promoted result for rounding, or the original width for truncation.</returns>
    private static object RoundInteger(object value, int precision, MidpointRounding mode)
    {
        if (value is UInt128 or BigInteger)
        {
            if (precision >= 0)
            {
                return value;
            }

            var rounded = WideIntegral(value, precision, mode);
            return value is UInt128 ? (object)checked((UInt128)rounded) : SqlBigNumber.Checked(rounded);
        }

        if (mode != MidpointRounding.ToZero)
        {
            value = value switch
            {
                byte or ushort or uint => Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture),
                ulong wide => (Int128)wide,
                _ => value,
            };
        }

        return precision >= 0 ? value : Integral(value, precision, mode);
    }

    /// <summary>Rounds fixed-point values without first converting them to floating point.</summary>
    /// <param name="number">Operand.</param>
    /// <param name="precision">Decimal places.</param>
    /// <param name="mode">Rounding policy.</param>
    /// <returns>Exact result.</returns>
    /// <exception cref="OverflowException">The rounded result exceeds the decimal range.</exception>
    private static decimal Fixed(decimal number, int precision, MidpointRounding mode)
    {
        const int limit = 28;
        if (precision >= 0)
        {
            return decimal.Round(number, Math.Min(precision, limit), mode);
        }

        if (precision < -limit)
        {
            const decimal halfNextPower = 50000000000000000000000000000M;
            if (precision == -limit - 1 && Increment(mode, decimal.Abs(number).CompareTo(halfNextPower), false))
            {
                throw new OverflowException("Rounded value exceeds the decimal range.");
            }

            return decimal.Zero;
        }

        var factor = (decimal)Powers[-precision];
        var remainder = number % factor;
        var whole = number - remainder;
        var comparison = decimal.Abs(remainder).CompareTo(factor / Halves);
        return Increment(mode, comparison, decimal.IsOddInteger(whole / factor)) ? whole + (decimal.Sign(number) * factor) : whole;
    }

    /// <summary>Scales binary numbers, retaining the input on nonfinite intermediate results.</summary>
    /// <param name="value">Operand.</param>
    /// <param name="precision">Decimal places.</param>
    /// <param name="mode">Rounding policy.</param>
    /// <returns>Rounded value.</returns>
    private static double Floating(double value, int precision, MidpointRounding mode)
    {
        if (!double.IsFinite(value))
        {
            return value;
        }

        const int radix = 10;
        var factor = Math.Pow(radix, Math.Abs((double)precision));
        if (double.IsInfinity(factor))
        {
            return precision < 0 ? Math.CopySign(0D, value) : value;
        }

        var result = precision < 0
            ? Math.Round(value / factor, mode) * factor
            : Scaled(value, factor, precision, mode) / factor;
        if (result == 0D)
        {
            return Math.CopySign(0D, value);
        }

        return double.IsFinite(result) ? result : value;
    }

    /// <summary>Uses the residual of an exact product to disambiguate artificial half-way cases.</summary>
    /// <param name="value">Operand.</param>
    /// <param name="factor">Scale factor.</param>
    /// <param name="precision">Decimal places.</param>
    /// <param name="mode">Rounding policy.</param>
    /// <returns>Rounded scaled number.</returns>
    private static double Scaled(double value, double factor, int precision, MidpointRounding mode)
    {
        const int exactLimit = 22;
        const double half = 0.5;
        var scaled = value * factor;
        if (mode != MidpointRounding.ToZero && precision is > 0 and <= exactLimit && Math.Abs(scaled - Math.Truncate(scaled)).CompareTo(half) == 0)
        {
            var error = Math.FusedMultiplyAdd(value, factor, -scaled);
            if (error != 0)
            {
                return error < 0 ? Math.Floor(scaled) : Math.Ceiling(scaled);
            }
        }

        return Math.Round(scaled, mode);
    }

    /// <summary>Rounds integral operands using a signed wide quotient and bounded remainder.</summary>
    /// <param name="value">Operand.</param>
    /// <param name="precision">Negative decimal places.</param>
    /// <param name="mode">Rounding policy.</param>
    /// <returns>Checked result in the original width.</returns>
    private static object Integral(object value, int precision, MidpointRounding mode)
    {
        var number = SqlWideMath.Integer(value);
        var result = Int128.Zero;
        if (precision >= -MaxPower)
        {
            var factor = Powers[-precision];
            var (quotient, remainder) = Int128.DivRem(number, factor);
            var comparison = Int128.Abs(remainder).CompareTo(factor / Halves);
            if (Increment(mode, comparison, Int128.IsOddInteger(quotient)))
            {
                quotient += Int128.Sign(number);
            }

            result = checked(quotient * factor);
        }

        return Narrow(value, result);
    }

    /// <summary>Chooses whether a discarded fraction increases the absolute result.</summary>
    /// <param name="mode">Rounding policy.</param>
    /// <param name="comparison">Magnitude relative to half a unit.</param>
    /// <param name="odd">Whether the truncated quotient is odd.</param>
    /// <returns>True when rounding away from zero.</returns>
    private static bool Increment(MidpointRounding mode, int comparison, bool odd) =>
        mode != MidpointRounding.ToZero && (comparison > 0 || (comparison == 0 && (mode == MidpointRounding.AwayFromZero || odd)));

    /// <summary>Rounds arbitrary precision integers with bounded decimal scale allocation.</summary>
    /// <param name="value">Original integral operand.</param>
    /// <param name="precision">Signed decimal precision.</param>
    /// <param name="mode">Rounding policy.</param>
    /// <returns>Checked result in the operand's domain.</returns>
    private static BigInteger WideIntegral(object value, int precision, MidpointRounding mode)
    {
        var number = SqlBigNumber.Integer(value);
        var places = -(long)precision;
        if (places > SqlBigNumber.MaximumDigits || places > number.GetBitLength())
        {
            return BigInteger.Zero;
        }

        var factor = SqlExactDecimal.Power((int)places);
        var quotient = BigInteger.DivRem(number, factor, out var remainder);
        var comparison = BigInteger.Abs(remainder).CompareTo(factor / Halves);
        if (Increment(mode, comparison, !quotient.IsEven))
        {
            quotient += number.Sign;
        }

        return quotient * factor;
    }

    /// <summary>Restores the original numeric width after rounding.</summary>
    /// <param name="value">Original number.</param>
    /// <param name="result">Rounded result.</param>
    /// <returns>Boxed integer.</returns>
    private static object Narrow(object value, Int128 result) => value switch
    {
        sbyte => (object)checked((sbyte)result),
        byte => checked((byte)result),
        short => checked((short)result),
        ushort => checked((ushort)result),
        int => checked((int)result),
        uint => checked((uint)result),
        long => checked((long)result),
        ulong => checked((ulong)result),
        _ => result,
    };
}
