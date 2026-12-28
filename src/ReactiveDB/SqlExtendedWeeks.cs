// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves parsed week fields using proleptic Gregorian epoch-day arithmetic.</summary>
internal static class SqlExtendedWeeks
{
    /// <summary>Number of days in every calendar week.</summary>
    private const int WeekLength = 7;

    /// <summary>Largest week accepted by the calendar input parser.</summary>
    private const int LastWeek = 53;

    /// <summary>Combines a week number and normalized weekday without the CLR year limits.</summary>
    /// <param name="year">Astronomical calendar year for Sunday- or Monday-based weeks.</param>
    /// <param name="isoYear">Astronomical ISO week year for ISO weeks.</param>
    /// <param name="unit">V for ISO weeks, U for Sunday-based weeks, or W for Monday-based weeks.</param>
    /// <param name="week">One-based ISO week, or calendar week including week zero.</param>
    /// <param name="weekday">Sunday-based weekday from zero through six, including normalized ISO weekdays.</param>
    /// <returns>The signed number of days since the Unix epoch.</returns>
    /// <exception cref="FormatException">A field is invalid or its result cannot fit an epoch-day value.</exception>
    internal static long Day(long year, long isoYear, char unit, int week, int weekday)
    {
        if (weekday is < 0 or >= WeekLength || week is < 0 or > LastWeek)
        {
            throw new FormatException("Invalid calendar week or weekday.");
        }

        try
        {
            return unit switch
            {
                'V' when week != 0 => Iso(isoYear, week, weekday),
                'U' => Calendar(year, week, weekday, 0),
                'W' => Calendar(year, week, weekday, 1),
                _ => throw new FormatException("Invalid calendar week convention."),
            };
        }
        catch (OverflowException error)
        {
            throw new FormatException("Calendar week exceeds the supported day range.", error);
        }
    }

    /// <summary>Anchors ISO week one on the Monday containing January fourth.</summary>
    /// <param name="year">ISO week year.</param>
    /// <param name="week">One-based week.</param>
    /// <param name="weekday">Sunday-based weekday.</param>
    /// <returns>Unix epoch days, allowing the final week to cross the year boundary.</returns>
    /// <exception cref="FormatException">The year has only 52 weeks.</exception>
    private static long Iso(long year, int week, int weekday)
    {
        const int fourth = 4;
        var anchor = SqlGregorian.Days(year, 1, fourth);
        var monday = checked(anchor - SqlIsoCalendar.MondayIndex(anchor));
        var offset = ((week - 1) * WeekLength) + ((weekday + WeekLength - 1) % WeekLength);
        var day = checked(monday + offset);
        return SqlIsoCalendar.IsoWeek(day).Year == year ? day : throw new FormatException("The ISO year does not have this week.");
    }

    /// <summary>Anchors calendar week one on the first requested weekday of January.</summary>
    /// <param name="year">Gregorian year.</param>
    /// <param name="week">Calendar week, including zero.</param>
    /// <param name="weekday">Sunday-based weekday.</param>
    /// <param name="firstDay">Sunday zero or Monday one.</param>
    /// <returns>Unix epoch days, allowing week zero and the final week to cross year boundaries.</returns>
    private static long Calendar(long year, int week, int weekday, int firstDay)
    {
        var anchor = SqlGregorian.Days(year, 1, 1);
        var januaryWeekday = (SqlIsoCalendar.MondayIndex(anchor) + 1) % WeekLength;
        var first = (firstDay - januaryWeekday + WeekLength) % WeekLength;
        var day = (weekday - firstDay + WeekLength) % WeekLength;
        return checked(anchor + first + ((week - 1) * WeekLength) + day);
    }
}
