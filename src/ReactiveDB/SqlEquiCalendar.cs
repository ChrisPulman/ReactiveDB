// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Computes calendar-rounded temporal histogram boundaries.</summary>
internal static class SqlEquiCalendar
{
    /// <summary>Months per calendar year.</summary>
    private const int MonthsPerYear = 12;

    /// <summary>Days used to interpolate fractional months.</summary>
    private const int MonthDays = 30;

    /// <summary>Whole months at which to discard day components.</summary>
    private const int HalfYear = 6;

    /// <summary>Whole days at which to discard clock time.</summary>
    private const int DayThreshold = 5;

    /// <summary>Computes ascending boundaries using calendar interval subtraction.</summary>
    /// <param name="lower">Exclusive lower input bound.</param>
    /// <param name="upper">Upper input bound.</param>
    /// <param name="count">Requested boundary count.</param>
    /// <returns>Ascending rounded timestamps.</returns>
    internal static DateTime[] Rounded(DateTime lower, DateTime upper, int count)
    {
        var months = (((upper.Year - lower.Year) * (double)MonthsPerYear) + upper.Month - lower.Month) / count;
        var days = (double)(upper.Day - lower.Day) / count;
        var micros = (double)(TimeOnly.FromDateTime(upper).Ticks - TimeOnly.FromDateTime(lower).Ticks) / TimeSpan.TicksPerMicrosecond / count;
        if (months > 0)
        {
            days += (months - Math.Floor(months)) * MonthDays;
        }

        if (days > 0)
        {
            micros += (days - Math.Floor(days)) * TimeSpan.MicrosecondsPerDay;
        }

        var monthStep = (int)months;
        var dayStep = monthStep >= HalfYear ? 0 : (int)days;
        var microStep = monthStep > 0 || dayStep >= DayThreshold ? 0 : RoundMicros(dayStep, (long)micros);
        var boundary = Ceiling(upper, monthStep, dayStep, microStep);
        if (monthStep <= 0 && dayStep <= 0 && microStep <= 0)
        {
            monthStep = 0;
            dayStep = 0;
            microStep = 1;
        }

        return Descending(lower, count, boundary, monthStep, dayStep, microStep);
    }

    /// <summary>Walks down from the rounded maximum and returns boundaries in ascending order.</summary>
    /// <param name="lower">Lower timestamp.</param>
    /// <param name="count">Requested count.</param>
    /// <param name="boundary">First upper boundary.</param>
    /// <param name="monthStep">Whole months.</param>
    /// <param name="dayStep">Whole days.</param>
    /// <param name="microStep">Clock time.</param>
    /// <returns>Ascending boundaries.</returns>
    private static DateTime[] Descending(DateTime lower, int count, DateTime boundary, int monthStep, int dayStep, long microStep)
    {
        var result = new List<DateTime>();
        while (boundary >= lower && result.Count < count)
        {
            result.Add(boundary);

            // Interval subtraction applies months first, then days, then microseconds.
            // Stop when the next boundary falls outside the representable timestamp range.
            try
            {
                boundary = boundary.AddMonths(-monthStep).AddDays(-dayStep).AddTicks(-microStep * TimeSpan.TicksPerMicrosecond);
            }
            catch (ArgumentOutOfRangeException)
            {
                break;
            }
        }

        result.Reverse();
        return result.ToArray();
    }

    /// <summary>Rounds the subday interval to its appropriate calendar unit.</summary>
    /// <param name="days">Whole days in the interval.</param>
    /// <param name="micros">Subday microseconds.</param>
    /// <returns>Rounded microseconds.</returns>
    private static long RoundMicros(int days, long micros)
    {
        const int half = 2;
        const int sixHours = 6;
        const int ten = 10;
        const int quarter = 15;
        var divisor = days > 0 ? TimeSpan.MicrosecondsPerHour : micros switch
        {
            >= sixHours * TimeSpan.MicrosecondsPerHour => TimeSpan.MicrosecondsPerHour,
            >= TimeSpan.MicrosecondsPerHour => quarter * TimeSpan.MicrosecondsPerMinute,
            >= ten * TimeSpan.MicrosecondsPerMinute => TimeSpan.MicrosecondsPerMinute,
            >= TimeSpan.MicrosecondsPerMinute => quarter * TimeSpan.MicrosecondsPerSecond,
            >= ten * TimeSpan.MicrosecondsPerSecond => TimeSpan.MicrosecondsPerSecond,
            _ => 1,
        };
        return (micros + (divisor / half)) / divisor * divisor;
    }

    /// <summary>Ceils a maximum timestamp according to the interval magnitude.</summary>
    /// <param name="value">Maximum timestamp.</param>
    /// <param name="months">Interval months.</param>
    /// <param name="days">Interval days.</param>
    /// <param name="micros">Interval microseconds.</param>
    /// <returns>Rounded timestamp.</returns>
    private static DateTime Ceiling(DateTime value, int months, int days, long micros)
    {
        if (months >= MonthsPerYear)
        {
            var start = new DateTime(value.Year, value.Month, 1, 0, 0, 0, value.Kind);
            return value == start ? value : start.AddMonths(1);
        }

        var unit = months > 0 || days >= 1 ? TimeSpan.TicksPerDay : micros switch
        {
            >= TimeSpan.MicrosecondsPerHour => TimeSpan.TicksPerHour,
            >= TimeSpan.MicrosecondsPerMinute => TimeSpan.TicksPerMinute,
            >= TimeSpan.MicrosecondsPerSecond => TimeSpan.TicksPerSecond,
            _ => TimeSpan.TicksPerMicrosecond,
        };
        var remainder = value.Ticks % unit;
        return remainder == 0 ? value : value.AddTicks(unit - remainder);
    }
}
