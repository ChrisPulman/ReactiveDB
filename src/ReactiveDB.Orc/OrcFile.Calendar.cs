// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Materializes dates encoded by historical mixed-calendar writers.</summary>
public static partial class OrcFile
{
    /// <summary>Unix day of 1582-10-15, immediately following Julian 1582-10-04.</summary>
    private const int CutoverDay = -141_427;

    /// <summary>Maps a chronological day to its Julian civil year, month and day.</summary>
    /// <param name="day">Day number relative to Gregorian 0001-01-01, before the cutover.</param>
    /// <returns>A date carrying the original calendar fields.</returns>
    /// <exception cref="FormatException">The original date cannot be expressed as a DateOnly.</exception>
    private static DateOnly JulianDate(long day)
    {
        const int epochDifference = 2;
        const int cycleDays = 1461;
        const int cycleYears = 4;
        if (day < -epochDifference)
        {
            throw new FormatException("ORC Julian date predates year one.");
        }

        // The first four Gregorian years have exactly the same month lengths as every Julian cycle.
        var index = (int)day + epochDifference;
        var template = DateOnly.FromDayNumber(index % cycleDays);
        var year = ((index / cycleDays) * cycleYears) + template.Year;
        if (template.Day > DateTime.DaysInMonth(year, template.Month))
        {
            throw new FormatException("A Julian leap day cannot be represented by DateOnly in this year.");
        }

        return new(year, template.Month, template.Day);
    }
}
