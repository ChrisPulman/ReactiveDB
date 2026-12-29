// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Extracts large Gregorian units and truncates to their year multiples.</summary>
internal static class SqlLargeCalendar
{
    /// <summary>Year widths for accepted calendar aliases.</summary>
    private static readonly FrozenDictionary<string, int> Widths = Create();

    /// <summary>Extracts or truncates a recognized unit.</summary>
    /// <param name="unit">Requested unit.</param>
    /// <param name="date">Timestamp.</param>
    /// <param name="asDate">Preserve date representation.</param>
    /// <param name="truncate">Whether to return a boundary.</param>
    /// <returns>Ordinal or temporal boundary.</returns>
    /// <exception cref="FormatException">Unsupported unit or unrepresentable boundary.</exception>
    internal static object Evaluate(string unit, DateTime date, bool asDate, bool truncate)
    {
        if (IsEra(unit, truncate))
        {
            return 1;
        }

        var width = Width(unit);

        const int decade = 10;
        if (!truncate)
        {
            return width == decade ? date.Year / width : ((date.Year - 1) / width) + 1;
        }

        var year = date.Year / width * width;
        if (year == 0)
        {
            throw new FormatException("Calendar truncation would require year zero.");
        }

        var result = new DateTime(year, 1, 1, 0, 0, 0, date.Kind);
        return asDate ? DateOnly.FromDateTime(result) : result;
    }

    /// <summary>Evaluates an astronomical year field or one of its boundaries.</summary>
    /// <param name="unit">Requested unit.</param>
    /// <param name="source">Original temporal value.</param>
    /// <param name="year">Astronomical year.</param>
    /// <param name="truncate">Whether to return the boundary.</param>
    /// <returns>Ordinal or temporal boundary.</returns>
    internal static object Extended(string unit, object source, long year, bool truncate)
    {
        if (IsEra(unit, truncate))
        {
            return year > 0 ? 1 : 0;
        }

        const int decade = 10;
        var width = Width(unit);
        if (truncate)
        {
            var boundary = SqlGregorian.Days((long)SqlExtendedTemporal.FloorDivide(year, width) * width, 1, 1);
            return SqlDateParts.TemporalResult((Int128)boundary * SqlExtendedTemporal.NanosPerDay, source);
        }

        var ordinal = width == decade ? SqlExtendedTemporal.FloorDivide(year, width) : SqlExtendedTemporal.FloorDivide(year - 1, width) + 1;
        return SqlExtendedTemporal.CalendarNumber((long)ordinal);
    }

    /// <summary>Recognizes the era field, which is one from year 1 and zero before it.</summary>
    /// <param name="unit">Calendar unit.</param>
    /// <param name="truncate">Whether a boundary is requested, which an era does not have.</param>
    /// <returns>Whether the era is requested.</returns>
    private static bool IsEra(string unit, bool truncate) => !truncate && unit.Equals("era", StringComparison.OrdinalIgnoreCase);

    /// <summary>Resolves the number of years in a large calendar unit.</summary>
    /// <param name="unit">Requested unit.</param>
    /// <returns>Unit width.</returns>
    /// <exception cref="FormatException">The unit name is not supported.</exception>
    private static int Width(string unit) => Widths.TryGetValue(unit, out var width)
        ? width
        : throw new FormatException($"Unsupported date unit '{unit}'.");

    /// <summary>Shares aliases with interval extraction.</summary>
    /// <returns>Year widths.</returns>
    private static FrozenDictionary<string, int> Create()
    {
        const int decade = 10;
        const int century = 100;
        const int millennium = 1000;
        var widths = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { "millennium", "millenniums", "millennia", "millenium", "mil", "mils" })
        {
            widths.Add(name, millennium);
        }

        foreach (var name in new[] { "century", "centuries", "cent", "c" })
        {
            widths.Add(name, century);
        }

        foreach (var name in new[] { "decade", "decades", "dec", "decs" })
        {
            widths.Add(name, decade);
        }

        return widths.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
