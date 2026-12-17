// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Scales the independent components of a calendar interval.</summary>
internal static class SqlIntervalScale
{
    /// <summary>Days represented by a fractional month during scaling.</summary>
    private const int DaysPerMonth = 30;

    /// <summary>Seconds represented by a fractional day.</summary>
    private const int SecondsPerDay = 86_400;

    /// <summary>Microseconds in one second.</summary>
    private const int MicrosPerSecond = 1_000_000;

    /// <summary>Precision used when cascading floating-point remainders.</summary>
    private const int RemainderDigits = 6;

    /// <summary>Dispatches temporal arithmetic, including interval scaling.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Arithmetic operator.</param>
    /// <returns>Result of the operation.</returns>
    internal static object Binary(object left, object right, string operation)
    {
        if (operation == "*" && left is Interval first)
        {
            return Multiply(first, right);
        }

        if (operation == "*" && right is Interval second)
        {
            return Multiply(second, left);
        }

        return operation == "/" && left is Interval interval ? Divide(interval, right) : SqlCalendarMath.Binary(left, right, operation);
    }

    /// <summary>Multiplies an interval by a numeric factor.</summary>
    /// <param name="interval">Interval to scale.</param>
    /// <param name="factor">Numeric factor.</param>
    /// <returns>Scaled interval.</returns>
    internal static Interval Multiply(Interval interval, object factor) => IsInteger(factor) ? Integral(interval, factor) : Fractional(interval, Number(factor));

    /// <summary>Divides an interval by a nonzero numeric factor.</summary>
    /// <param name="interval">Interval to scale.</param>
    /// <param name="divisor">Numeric divisor.</param>
    /// <returns>Scaled interval.</returns>
    /// <exception cref="DivideByZeroException">The divisor is zero.</exception>
    internal static Interval Divide(Interval interval, object divisor)
    {
        var number = Number(divisor);
        return number == 0 ? throw new DivideByZeroException() : Fractional(interval, 1 / number);
    }

    /// <summary>Negates each interval component with overflow checks.</summary>
    /// <param name="interval">Interval to negate.</param>
    /// <returns>Negated interval.</returns>
    internal static Interval Negate(Interval interval) => new(checked(-interval.Months), checked(-interval.Days), checked(-interval.Microseconds));

    /// <summary>Preserves exact integer products.</summary>
    /// <param name="interval">Input interval.</param>
    /// <param name="factor">Integral factor.</param>
    /// <returns>Scaled interval.</returns>
    private static Interval Integral(Interval interval, object factor)
    {
        var value = factor is Int128 wide ? wide : (Int128)Convert.ToDecimal(factor, CultureInfo.InvariantCulture);
        return new(checked((int)(interval.Months * value)), checked((int)(interval.Days * value)), checked((long)(interval.Microseconds * value)));
    }

    /// <summary>Converts supported numeric values to a floating-point factor.</summary>
    /// <param name="value">Factor or divisor.</param>
    /// <returns>Numeric value.</returns>
    /// <exception cref="FormatException">The operand is not numeric.</exception>
    private static double Number(object value) => value switch
    {
        Int128 wide => (double)wide,
        float or double or decimal => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        _ when IsInteger(value) => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        _ => throw new FormatException("Interval scaling requires a numeric operand."),
    };

    /// <summary>Recognizes integer factors without accepting strings or booleans.</summary>
    /// <param name="value">Factor.</param>
    /// <returns>Whether the value is an integer.</returns>
    private static bool IsInteger(object value) => value is byte or sbyte or short or ushort or int or uint or long or ulong or Int128;

    /// <summary>Cascades fractional months and days into smaller units.</summary>
    /// <param name="interval">Input interval.</param>
    /// <param name="factor">Floating-point factor.</param>
    /// <returns>Scaled interval.</returns>
    /// <exception cref="OverflowException">A result component is outside its supported range.</exception>
    private static Interval Fractional(Interval interval, double factor)
    {
        if (!double.IsFinite(factor))
        {
            throw new OverflowException("Interval scaling factor must be finite.");
        }

        var monthTotal = interval.Months * factor;
        var dayTotal = interval.Days * factor;
        var months = Component(monthTotal);
        var days = Component(dayTotal);
        var monthDays = Math.Round((monthTotal - months) * DaysPerMonth, RemainderDigits, MidpointRounding.ToEven);
        var wholeDays = (int)monthDays;
        var seconds = Math.Round(((dayTotal - days) + (monthDays - wholeDays)) * SecondsPerDay, RemainderDigits, MidpointRounding.ToEven);
        var carry = (int)(seconds / SecondsPerDay);
        days = checked(days + carry + wholeDays);
        seconds -= carry * SecondsPerDay;
        var micros = Math.Round((interval.Microseconds * factor) + (seconds * MicrosPerSecond), MidpointRounding.ToEven);
        return new(months, days, checked((long)micros));
    }

    /// <summary>Validates and truncates a calendar component.</summary>
    /// <param name="value">Scaled component.</param>
    /// <returns>Whole component toward zero.</returns>
    /// <exception cref="OverflowException">The component is outside its supported range.</exception>
    private static int Component(double value) => value < int.MinValue || value > int.MaxValue
        ? throw new OverflowException("Interval component is outside its supported range.")
        : checked((int)value);
}
