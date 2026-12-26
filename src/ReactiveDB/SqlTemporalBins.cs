// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Interpolates temporal boundaries in calendar or epoch units.</summary>
internal static class SqlTemporalBins
{
    /// <summary>Recognizes supported temporal domains.</summary>
    /// <param name="value">SQL operand.</param>
    /// <returns>Whether a temporal reader is required.</returns>
    internal static bool Supports(object value) => value is DateOnly or DateTime or DateTimeOffset;

    /// <summary>Builds boundaries using the upper bound's type.</summary>
    /// <param name="minimum">Lower bound.</param>
    /// <param name="maximum">Upper bound.</param>
    /// <param name="count">Requested bucket count.</param>
    /// <param name="nice">Whether to round calendar components.</param>
    /// <returns>Immutable upper boundaries.</returns>
    /// <exception cref="FormatException">Reversed or incompatible bounds.</exception>
    internal static ReadOnlyCollection<object?> Create(object minimum, object maximum, int count, bool nice)
    {
        var lower = Timestamp(minimum);
        var upper = Timestamp(maximum);
        if (upper < lower)
        {
            throw new FormatException("The upper temporal boundary precedes the lower boundary.");
        }

        if (upper == lower)
        {
            return Array.AsReadOnly<object?>([maximum]);
        }

        if (nice)
        {
            var zone = SqlSessionZone.For(maximum);
            var rounded = SqlEquiCalendar.Rounded(Timestamp(SqlSessionZone.Civil(minimum)), Timestamp(SqlSessionZone.Civil(maximum)), count);
            var dates = new object?[rounded.Length];
            for (var i = 0; i < dates.Length; i++)
            {
                dates[i] = zone?.Restore(rounded[i], maximum) ?? ConvertBoundary(rounded[i], maximum);
            }

            return Array.AsReadOnly(dates);
        }

        var bins = SqlEquiInteger.Create(Microseconds(lower), Microseconds(upper), count, false);
        var result = new object?[bins.Count];
        for (var index = 0; index < result.Length; index++)
        {
            var ticks = DateTime.UnixEpoch.Ticks + ((long)bins[index]! * TimeSpan.TicksPerMicrosecond);
            result[index] = ConvertBoundary(new(ticks, DateTimeKind.Unspecified), maximum);
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Reads a timestamp at UTC for absolute instants.</summary>
    /// <param name="value">Temporal operand.</param>
    /// <returns>Timestamp for interpolation.</returns>
    /// <exception cref="FormatException">Incompatible value.</exception>
    private static DateTime Timestamp(object value) => value switch
    {
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        DateTimeOffset instant => instant.UtcDateTime,
        DateTime time => time,
        _ => throw new FormatException("Expected a date or timestamp for both boundaries."),
    };

    /// <summary>Converts a timestamp into epoch microseconds.</summary>
    /// <param name="time">Input timestamp.</param>
    /// <returns>Signed microseconds.</returns>
    private static long Microseconds(DateTime time) => (time.Ticks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerMicrosecond;

    /// <summary>Restores the output domain after interpolation.</summary>
    /// <param name="boundary">Generated timestamp.</param>
    /// <param name="maximum">Upper operand.</param>
    /// <returns>Typed boundary.</returns>
    private static object ConvertBoundary(DateTime boundary, object maximum) => maximum switch
    {
        DateOnly => DateOnly.FromDateTime(boundary),
        DateTimeOffset => new DateTimeOffset(boundary.Ticks, TimeSpan.Zero),
        _ => boundary,
    };
}
