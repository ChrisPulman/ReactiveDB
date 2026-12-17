// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Calendar and fixed-duration timestamp buckets.</summary>
internal static class SqlTimeBucket
{
    /// <summary>Shared zero offset for omitted alignment.</summary>
    private static readonly object DefaultOffset = new Interval(0, 0, 0);

    /// <summary>Validates arity before reading rows.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="args">Width, input and optional alignment.</param>
    /// <returns>Bound bucket reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        const int pair = 2;
        const int triple = 3;
        if (args.Count is < pair or > triple)
        {
            throw new FormatException("TIME_BUCKET requires two or three arguments.");
        }

        return row => Evaluate(args[0](row), args[1](row), args.Count == triple ? args[pair](row) : DefaultOffset);
    }

    /// <summary>Truncates to the aligned interval grid.</summary>
    /// <param name="width">Positive bucket width.</param>
    /// <param name="input">Date or timestamp.</param>
    /// <param name="alignment">Origin or interval offset.</param>
    /// <returns>Bucket boundary with the input temporal type.</returns>
    /// <exception cref="FormatException">Invalid width or input.</exception>
    private static object? Evaluate(object? width, object? input, object? alignment)
    {
        if (width is null || input is null || alignment is null)
        {
            return null;
        }

        if (width is not Interval period)
        {
            throw new FormatException("Bucket width must be an interval.");
        }

        var result = Calculate(period, Date(input), alignment);
        return input is DateOnly ? (object)DateOnly.FromDateTime(result) : result;
    }

    /// <summary>Calculates an aligned timestamp.</summary>
    /// <param name="period">Width.</param>
    /// <param name="stamp">Input.</param>
    /// <param name="alignment">Origin or offset.</param>
    /// <returns>Boundary.</returns>
    /// <exception cref="FormatException">Invalid width.</exception>
    private static DateTime Calculate(Interval period, DateTime stamp, object alignment)
    {
        var offset = alignment is Interval shift ? shift : default(Interval);
        var month = period.Months != 0;
        if (period.Months < 0 || (month && (period.Days != 0 || period.Microseconds != 0)))
        {
            throw new FormatException("Month bucket widths must be positive and contain only months.");
        }

        const int MondayDay = 3;
        const int originYear = 2000;
        var origin = alignment is Interval ? new DateOnly(originYear, 1, month ? 1 : MondayDay).ToDateTime(TimeOnly.MinValue) : Date(alignment);
        stamp = Shift(stamp, offset, true);
        DateTime result;
        if (month)
        {
            const int monthsPerYear = 12;
            var index = ((stamp.Year - 1) * monthsPerYear) + stamp.Month - 1;
            var anchor = ((origin.Year - 1) * monthsPerYear) + origin.Month - 1;
            var bucket = anchor + (Floor(index - anchor, period.Months) * period.Months);
            result = DateTime.MinValue.AddMonths(checked((int)bucket));
        }
        else
        {
            const long microsPerDay = TimeSpan.TicksPerDay / TimeSpan.TicksPerMicrosecond;
            var micros = checked(((long)period.Days * microsPerDay) + period.Microseconds);
            if (micros <= 0)
            {
                throw new FormatException("Bucket width must be positive.");
            }

            var originTicks = origin.Ticks / TimeSpan.TicksPerMicrosecond;
            var delta = (stamp.Ticks / TimeSpan.TicksPerMicrosecond) - originTicks;
            var boundary = checked(originTicks + (Floor(delta, micros) * micros));
            result = new(checked(boundary * TimeSpan.TicksPerMicrosecond), DateTimeKind.Unspecified);
        }

        result = DateTime.SpecifyKind(Shift(result, offset, false), stamp.Kind);
        return result;
    }

    /// <summary>Divides with floor semantics for negative offsets.</summary>
    /// <param name="value">Offset.</param>
    /// <param name="divisor">Positive width.</param>
    /// <returns>Bucket number.</returns>
    private static long Floor(long value, long divisor) => (value / divisor) - (value < 0 && value % divisor != 0 ? 1 : 0);

    /// <summary>Applies a symbolic offset.</summary>
    /// <param name="value">Timestamp.</param>
    /// <param name="offset">Offset.</param>
    /// <param name="subtract">Invert components.</param>
    /// <returns>Shifted timestamp.</returns>
    private static DateTime Shift(DateTime value, Interval offset, bool subtract)
    {
        var sign = subtract ? -1 : 1;
        return value.AddMonths(checked(offset.Months * sign)).AddDays(checked(offset.Days * sign))
            .AddTicks(checked(offset.Microseconds * TimeSpan.TicksPerMicrosecond * sign));
    }

    /// <summary>Validates date or timestamp input.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Timestamp.</returns>
    /// <exception cref="FormatException">Unsupported temporal type.</exception>
    private static DateTime Date(object value) => value switch
    {
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        DateTime stamp => stamp,
        _ => throw new FormatException("TIME_BUCKET requires a date or timestamp."),
    };
}
