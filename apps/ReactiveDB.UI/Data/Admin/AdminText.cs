// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Shows and compares the values of administration lists.</summary>
internal static class AdminText
{
    /// <summary>Format of local times, which sorts like the time itself.</summary>
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    /// <summary>Shortest duration that has a number of its own, in seconds.</summary>
    private const double ShortestSeconds = 0.001;

    /// <summary>Largest duration that can be shown, in seconds.</summary>
    private const double LongestSeconds = int.MaxValue;

    /// <summary>Selects what a grid shows for a value. Numbers stay numbers, so that they can be summed.</summary>
    /// <param name="value">Original value.</param>
    /// <param name="format">How to show it.</param>
    /// <returns>A number or text. A missing value is empty.</returns>
    internal static object Display(object? value, AdminFormat format)
    {
        if (value is null)
        {
            return string.Empty;
        }

        return format is AdminFormat.Text or AdminFormat.Id && CellText.IsNumeric(value) ? value : Format(value, format);
    }

    /// <summary>Writes a value for people.</summary>
    /// <param name="value">Original value.</param>
    /// <param name="format">How to show it.</param>
    /// <returns>The text, empty for a missing value.</returns>
    internal static string Format(object? value, AdminFormat format) => format switch
    {
        _ when value is null => string.Empty,
        AdminFormat.Size when Number(value) is { } bytes => StatusText.Size((long)bytes),
        AdminFormat.Seconds when Number(value) is > 0 and < ShortestSeconds => "< 1 ms",
        AdminFormat.Seconds when Number(value) is { } seconds => StatusText.Duration(TimeSpan.FromSeconds(Math.Clamp(seconds, 0, LongestSeconds))),
        AdminFormat.Percent when Number(value) is { } percent => $"{percent:0.#}%",
        AdminFormat.Time => Time(value),
        AdminFormat.YesNo => IsTrue(value) ? "yes" : "no",
        AdminFormat.Id => CellText.Format(value),
        _ when Number(value) is { } number && CellText.IsNumeric(value) && number % 1 is 0 => number.ToString("N0", CultureInfo.CurrentCulture),
        _ => CellText.Format(value),
    };

    /// <summary>Reads a number that a source returns as any numeric type or as text.</summary>
    /// <param name="value">Original value.</param>
    /// <returns>The number, or null.</returns>
    internal static double? Number(object? value) => value switch
    {
        null => null,
        bool flag => flag ? 1 : 0,
        string text => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null,
        _ => double.TryParse(CellText.Format(value), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null,
    };

    /// <summary>Reads a yes or no answer that a source returns as a Boolean value, a number or a word.</summary>
    /// <param name="value">Original value.</param>
    /// <returns>Whether the answer is yes.</returns>
    internal static bool IsTrue(object? value) => value switch
    {
        bool flag => flag,
        string text => text.Equals("yes", StringComparison.OrdinalIgnoreCase) || text.Equals("on", StringComparison.OrdinalIgnoreCase) || text is "1",
        _ => Number(value) is not (null or 0),
    };

    /// <summary>Writes the present time of day.</summary>
    /// <param name="time">Clock.</param>
    /// <returns>Hours, minutes and seconds.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Clock(TimeProvider time) => time.GetLocalNow().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Orders two values: numbers by size, times by time and everything else as text. Missing values come first.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    internal static int Compare(object? left, object? right) => (left, right) switch
    {
        (null, null) => 0,
        (null, _) => -1,
        (_, null) => 1,
        (DateTime first, DateTime second) => first.CompareTo(second),
        (DateTimeOffset first, DateTimeOffset second) => first.CompareTo(second),
        _ when CellText.IsNumeric(left) && CellText.IsNumeric(right) => Number(left).GetValueOrDefault().CompareTo(Number(right).GetValueOrDefault()),
        _ => string.Compare(CellText.Format(left), CellText.Format(right), StringComparison.CurrentCultureIgnoreCase),
    };

    /// <summary>Writes a point in time in the time zone of the user.</summary>
    /// <param name="value">Original value. A time without a zone is shown as it is.</param>
    /// <returns>The text.</returns>
    private static string Time(object value) => value switch
    {
        DateTimeOffset time => time.ToLocalTime().ToString(TimeFormat, CultureInfo.InvariantCulture),
        DateTime { Kind: DateTimeKind.Utc } time => time.ToLocalTime().ToString(TimeFormat, CultureInfo.InvariantCulture),
        DateTime time => time.ToString(TimeFormat, CultureInfo.InvariantCulture),
        _ => CellText.Format(value),
    };
}
