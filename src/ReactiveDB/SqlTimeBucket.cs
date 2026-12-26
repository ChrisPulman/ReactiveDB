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
    /// <param name="width">Bucket width.</param>
    /// <param name="input">Date or timestamp.</param>
    /// <param name="alignment">Offset interval or origin.</param>
    /// <returns>Bucket start in the input's temporal unit, or the input itself when infinite.</returns>
    /// <exception cref="FormatException">Invalid width or operands.</exception>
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

        if (alignment is string zone)
        {
            return Zoned(period, input, zone);
        }

        if (SqlSessionZone.For(input) is { } session)
        {
            return InSession(session, period, input, alignment);
        }

        return input is SqlExtendedTemporal { IsInfinite: true } ? input : SqlDateParts.TemporalResult(Calculate(period, Instant(input), alignment), input);
    }

    /// <summary>Aligns the grid on the session calendar.</summary>
    /// <param name="session">Session zone.</param>
    /// <param name="period">Width on the local calendar.</param>
    /// <param name="input">Finite instant.</param>
    /// <param name="alignment">Offset interval or origin.</param>
    /// <returns>Boundary in the representation of the input.</returns>
    private static object InSession(SqlSessionZone session, Interval period, object input, object alignment)
    {
        var local = session.Render(input);
        return session.Restore(SqlDateParts.TemporalResult(Calculate(period, Instant(local), SqlSessionZone.Civil(alignment)), local), input);
    }

    /// <summary>Aligns the grid on the local calendar and converts its boundary back to an instant.</summary>
    /// <param name="period">Width on the local calendar.</param>
    /// <param name="input">Timestamp with time zone.</param>
    /// <param name="zone">IANA zone identifier.</param>
    /// <returns>The boundary as a UTC instant.</returns>
    /// <exception cref="FormatException">Unknown zone or timestamp without a time zone.</exception>
    private static object Zoned(Interval period, object input, string zone)
    {
        if (!SqlExtendedTemporal.Aware(input) || SqlZoneRules.Find(zone) is not { } rules)
        {
            throw new FormatException("A named bucket zone requires TIMESTAMPTZ and a known IANA zone.");
        }

        if (input is SqlExtendedTemporal { IsInfinite: true })
        {
            return input;
        }

        var instant = Instant(input);
        var boundary = Calculate(period, instant + rules.UtcOffset(instant), DefaultOffset);
        return SqlDateParts.TemporalResult(boundary - rules.LocalOffset(boundary, out _), input);
    }

    /// <summary>Calculates a bucket boundary on exact epoch nanoseconds.</summary>
    /// <param name="period">Bucket width.</param>
    /// <param name="stamp">Input epoch nanoseconds.</param>
    /// <param name="alignment">Offset interval or origin.</param>
    /// <returns>Bucket start in epoch nanoseconds.</returns>
    /// <exception cref="FormatException">Invalid width.</exception>
    private static Int128 Calculate(Interval period, Int128 stamp, object alignment)
    {
        var offset = alignment is Interval shift ? shift : default(Interval);
        var month = period.Months != 0;
        if (period.Months < 0 || (month && (period.Days != 0 || period.Microseconds != 0)))
        {
            throw new FormatException("Month bucket widths must be positive and contain only months.");
        }

        const int mondayDay = 3;
        const int originYear = 2000;
        var origin = alignment is Interval
            ? (Int128)SqlGregorian.Days(originYear, 1, month ? 1 : mondayDay) * SqlExtendedTemporal.NanosPerDay
            : Instant(alignment);
        stamp = SqlCalendarMath.ShiftNanoseconds(stamp, offset, -1);
        Int128 result;
        if (month)
        {
            var bucket = MonthIndex(origin) + (Floor(MonthIndex(stamp) - MonthIndex(origin), period.Months) * period.Months);
            var year = (long)Floor(bucket, SqlGregorian.MonthsPerYear);
            result = (Int128)SqlGregorian.Days(year, (int)(bucket - (year * SqlGregorian.MonthsPerYear)) + 1, 1) * SqlExtendedTemporal.NanosPerDay;
        }
        else
        {
            var nanos = ((Int128)period.Days * SqlExtendedTemporal.NanosPerDay) + ((Int128)period.Microseconds * SqlExtendedTemporal.NanosPerMicrosecond);
            if (nanos <= 0)
            {
                throw new FormatException("Bucket width must be positive.");
            }

            result = origin + (Floor(stamp - origin, nanos) * nanos);
        }

        return SqlCalendarMath.ShiftNanoseconds(result, offset, 1);
    }

    /// <summary>Counts months from year zero to the month containing an instant.</summary>
    /// <param name="nanos">Epoch nanoseconds.</param>
    /// <returns>Signed month index.</returns>
    private static Int128 MonthIndex(Int128 nanos)
    {
        var (year, month, _) = SqlGregorian.Fields((long)SqlExtendedTemporal.FloorDivide(nanos, SqlExtendedTemporal.NanosPerDay));
        return ((Int128)year * SqlGregorian.MonthsPerYear) + month - 1;
    }

    /// <summary>Divides toward negative infinity.</summary>
    /// <param name="value">Dividend.</param>
    /// <param name="divisor">Positive divisor.</param>
    /// <returns>Floor quotient.</returns>
    private static Int128 Floor(Int128 value, Int128 divisor) => (value / divisor) - (value % divisor < 0 ? 1 : 0);

    /// <summary>Reads a finite date or timestamp as epoch nanoseconds.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Signed nanoseconds.</returns>
    /// <exception cref="FormatException">Non-calendar or infinite operand.</exception>
    private static Int128 Instant(object value) => SqlExtendedTemporal.IsCalendar(value)
        ? SqlExtendedTemporal.EpochNanoseconds(value)
        : throw new FormatException("TIME_BUCKET requires a date or timestamp.");
}
