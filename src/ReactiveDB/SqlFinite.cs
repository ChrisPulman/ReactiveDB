// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Classifies numeric IEEE values and represented calendar values.</summary>
internal static class SqlFinite
{
    /// <summary>Identifies a binary floating-point declaration.</summary>
    /// <param name="type">SQL scalar type.</param>
    /// <returns>Whether a floating operation preserves the type.</returns>
    internal static bool IsFloating(string? type) => type is "REAL" or "FLOAT" or "DOUBLE";

    /// <summary>Checks whether an operand has a finite value.</summary>
    /// <param name="value">Numeric, date or timestamp operand.</param>
    /// <returns>Boxed Boolean.</returns>
    internal static object Finite(object value) => SqlComparison.Box(value is UInt128 or BigInteger || double.IsFinite(Number(value, true)))!;

    /// <summary>Checks either sign of infinity.</summary>
    /// <param name="value">Numeric, date or timestamp operand.</param>
    /// <returns>Boxed Boolean.</returns>
    internal static object Infinite(object value) => SqlComparison.Box(value is not (UInt128 or BigInteger) && double.IsInfinity(Number(value, true)))!;

    /// <summary>Checks IEEE not-a-number values.</summary>
    /// <param name="value">Numeric operand.</param>
    /// <returns>Boxed Boolean.</returns>
    internal static object NaN(object value) => SqlComparison.Box(value is not (UInt128 or BigInteger) && double.IsNaN(Number(value, false)))!;

    /// <summary>Reads the sign bit, including for negative zero and signed NaNs.</summary>
    /// <param name="value">Numeric operand.</param>
    /// <returns>Boxed Boolean.</returns>
    internal static object SignBit(object value) => SqlComparison.Box(value switch
    {
        UInt128 => false,
        BigInteger integer => integer.Sign < 0,
        _ => double.IsNegative(Number(value, false)),
    })!;

    /// <summary>Binds NEXTAFTER with its known numeric precision and null propagation.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Two bound operand readers.</param>
    /// <returns>Reader carrying its result type when both operand types are known.</returns>
    internal static Func<T, object?> BindNextAfter<T>(List<Func<T, object?>> args)
    {
        var first = SqlTypeInspection.Declaration(args[0]);
        var second = SqlTypeInspection.Declaration(args[1]);
        var declaration = NextAfterType(first, second);
        return SqlDeclaredReader<T>.Bind(
            row => args[0](row) is { } source ? NextAfter(source, args[1](row)) : null,
            declaration);
    }

    /// <summary>Validates the input domain without converting floating-point values to decimal.</summary>
    /// <param name="value">Operand.</param>
    /// <param name="calendar">Whether calendar values are accepted.</param>
    /// <returns>Floating-point classification operand.</returns>
    /// <exception cref="FormatException">Unsupported input type.</exception>
    internal static double Number(object value, bool calendar)
    {
        if (calendar && SqlExtendedTemporal.IsCalendar(value))
        {
            return value switch
            {
                SqlExtendedTemporal { IsInfinite: true, Count: < 0 } => double.NegativeInfinity,
                SqlExtendedTemporal { IsInfinite: true } => double.PositiveInfinity,
                _ => 0,
            };
        }

        return SqlComparison.IsNumber(value)
            ? SqlWideMath.ToDouble(value)
            : throw new FormatException("Expected a compatible numeric or calendar operand.");
    }

    /// <summary>Resolves NEXTAFTER precision without evaluating either operand.</summary>
    /// <param name="first">First operand declaration, if known.</param>
    /// <param name="second">Second operand declaration, if known.</param>
    /// <returns>FLOAT or DOUBLE for numeric inputs, otherwise null.</returns>
    private static string? NextAfterType(string? first, string? second)
    {
        if (!Known(first) || !Known(second))
        {
            return null;
        }

        var left = SqlTypeInfo.Describe(first!);
        var right = SqlTypeInfo.Describe(second!);
        if (left.Radix is null || right.Radix is null)
        {
            return null;
        }

        return left.Name == "REAL" && right.Name == "REAL" ? "REAL" : "DOUBLE";

        static bool Known(string? name) => name is not (null or "NULL" or SqlSetType.TextLiteral);
    }

    /// <summary>Moves one representable number toward a target of the same or a wider precision.</summary>
    /// <param name="source">Starting value.</param>
    /// <param name="target">Direction of movement.</param>
    /// <returns>Adjacent number or null for missing operands.</returns>
    private static object? NextAfter(object source, object? target)
    {
        if (target is null)
        {
            return null;
        }

        return source is float single && target is float direction
            ? (object)Step(single, direction)
            : Step(Number(source, false), Number(target, false));
    }

    /// <summary>Preserves the target sign for equal zeros and propagates unordered operands.</summary>
    /// <typeparam name="T">IEEE floating-point type.</typeparam>
    /// <param name="source">Starting value.</param>
    /// <param name="target">Direction of movement.</param>
    /// <returns>Next representable value or the equal target.</returns>
    private static T Step<T>(T source, T target)
        where T : IFloatingPointIeee754<T>
    {
        if (source < target)
        {
            return T.BitIncrement(source);
        }

        if (source > target)
        {
            return T.BitDecrement(source);
        }

        return T.IsNaN(source) ? source : target;
    }
}
