// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Smallest and largest value of an ORC column, as values that a list can show.</summary>
/// <param name="Minimum">Smallest value, or null when the file does not tell.</param>
/// <param name="Maximum">Largest value, or null when the file does not tell.</param>
/// <param name="Sum">Sum of the numbers or of the lengths of the texts, or null.</param>
internal readonly record struct OrcRange(object? Minimum, object? Maximum, object? Sum = null)
{
    /// <summary>Reads the statistics of a column.</summary>
    /// <param name="statistics">Statistics of the file.</param>
    /// <returns>The values. Columns without an order have none.</returns>
    internal static OrcRange Of(OrcColumnStatistics statistics) => statistics switch
    {
        { Integer: { } range } => new(range.Minimum, range.Maximum, range.Sum),
        { FloatingPoint: { } range } => new(range.Minimum, range.Maximum, range.Sum),
        { Decimal: { } range } => new(range.Minimum, range.Maximum, range.Sum),
        { Text: { } range } => new(range.Minimum ?? range.LowerBound, range.Maximum ?? range.UpperBound, range.Sum),
        { Date: { } range } => new(Day(range.Minimum), Day(range.Maximum)),
        { Timestamp: { } range } => new(Time(range.MinimumUtc ?? range.Minimum), Time(range.MaximumUtc ?? range.Maximum)),
        { BinarySum: { } length } => new(null, null, length),
        _ => default,
    };

    /// <summary>Converts a date.</summary>
    /// <param name="days">Days since 1970, or null.</param>
    /// <returns>The date, or null when it is missing or out of range.</returns>
    private static DateOnly? Day(int? days)
    {
        var number = DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber + (long?)days;
        return number is { } day && day >= DateOnly.MinValue.DayNumber && day <= DateOnly.MaxValue.DayNumber ? DateOnly.FromDayNumber((int)day) : null;
    }

    /// <summary>Converts a time.</summary>
    /// <param name="milliseconds">Milliseconds since 1970, or null.</param>
    /// <returns>The time, or null when it is missing or out of range.</returns>
    private static DateTime? Time(long? milliseconds) =>
        milliseconds is { } number && number >= DateTimeOffset.MinValue.ToUnixTimeMilliseconds() && number <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
            ? DateTimeOffset.FromUnixTimeMilliseconds(number).UtcDateTime
            : null;
}
