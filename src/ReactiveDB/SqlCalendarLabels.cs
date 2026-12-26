// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Reads invariant calendar labels and month endpoints.</summary>
internal static class SqlCalendarLabels
{
    /// <summary>Returns the English weekday name.</summary>
    /// <param name="value">Date or timestamp.</param>
    /// <returns>Weekday name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string DayName(object value) => CultureInfo.InvariantCulture.DateTimeFormat.GetDayName(Date(value).DayOfWeek);

    /// <summary>Returns the English month name.</summary>
    /// <param name="value">Date or timestamp.</param>
    /// <returns>Month name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string MonthName(object value) => CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(Date(value).Month);

    /// <summary>Returns the last date in the same month.</summary>
    /// <param name="value">Date or timestamp.</param>
    /// <returns>Calendar date.</returns>
    internal static DateOnly LastDay(object value)
    {
        var date = Date(value);
        return new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
    }

    /// <summary>Returns the number of days in the input month.</summary>
    /// <param name="value">Date or timestamp.</param>
    /// <returns>Number of days in the month.</returns>
    /// <exception cref="FormatException">The input is not a date or timestamp.</exception>
    internal static int DaysInMonth(object value)
    {
        var date = Date(value);
        return DateTime.DaysInMonth(date.Year, date.Month);
    }

    /// <summary>Validates a date or timestamp.</summary>
    /// <param name="value">Input value.</param>
    /// <returns>Calendar date.</returns>
    /// <exception cref="FormatException">The input is not a date or timestamp.</exception>
    private static DateOnly Date(object value) => SqlSessionZone.Civil(value) switch
    {
        DateOnly date => date,
        DateTime local => DateOnly.FromDateTime(local),
        DateTimeOffset instant => DateOnly.FromDateTime(instant.UtcDateTime),
        _ => throw new FormatException("Expected a date or timestamp."),
    };
}
