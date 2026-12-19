// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Proleptic Gregorian conversion using astronomical years and Unix epoch days.</summary>
internal static class SqlGregorian
{
    /// <summary>Months in a Gregorian year.</summary>
    internal const int MonthsPerYear = 12;

    /// <summary>Years in the repeating Gregorian leap cycle.</summary>
    private const int YearsPerEra = 400;

    /// <summary>Days in one Gregorian leap cycle.</summary>
    private const int DaysPerEra = 146_097;

    /// <summary>Distance between the March-based era origin and the Unix epoch.</summary>
    private const int EpochShift = 719_468;

    /// <summary>Month where the computational year starts.</summary>
    private const int March = 3;

    /// <summary>Year cycle between ordinary leap days.</summary>
    private const int LeapPeriod = 4;

    /// <summary>Years between leap exceptions.</summary>
    private const int Century = 100;

    /// <summary>Days in an ordinary year.</summary>
    private const int OrdinaryYear = 365;

    /// <summary>Five-month period used in the March-based calendar.</summary>
    private const int MonthGroup = 5;

    /// <summary>Days in one March-based five-month period.</summary>
    private const int GroupDays = 153;

    /// <summary>Adjustment for integer division at the month boundary.</summary>
    private const int MonthBias = 2;

    /// <summary>Converts a validated civil day to its Unix epoch day offset.</summary>
    /// <param name="year">Astronomical year.</param>
    /// <param name="month">One-based month.</param>
    /// <param name="day">One-based day.</param>
    /// <returns>Signed Unix epoch days.</returns>
    /// <exception cref="FormatException">The given calendar date does not exist.</exception>
    internal static long Days(long year, int month, int day)
    {
        if (month is < 1 or > MonthsPerYear || day < 1 || day > DaysInMonth(year, month))
        {
            throw new FormatException("Invalid Gregorian date.");
        }

        // Moving January and February into the preceding year makes leap day the last day of the cycle.
        var adjustedYear = month < March ? year - 1 : year;
        var era = (long)SqlExtendedTemporal.FloorDivide(adjustedYear, YearsPerEra);
        var yearOfEra = adjustedYear - (era * YearsPerEra);
        var rotated = month - March + (month < March ? MonthsPerYear : 0);
        var dayOfYear = (((GroupDays * rotated) + MonthBias) / MonthGroup) + day - 1;
        return checked((era * DaysPerEra) + (yearOfEra * OrdinaryYear) + (yearOfEra / LeapPeriod) - (yearOfEra / Century) + dayOfYear - EpochShift);
    }

    /// <summary>Converts a Unix epoch day to astronomical Gregorian fields.</summary>
    /// <param name="days">Signed epoch day count.</param>
    /// <returns>Year, one-based month and one-based day.</returns>
    internal static (long Year, int Month, int Day) Fields(long days)
    {
        const int leapCycleDays = OrdinaryYear * LeapPeriod;
        const int centuryDays = 36_524;
        var shifted = days + EpochShift;
        var era = (long)SqlExtendedTemporal.FloorDivide(shifted, DaysPerEra);
        var dayOfEra = (int)(shifted - (era * DaysPerEra));
        var yearOfEra = (dayOfEra - (dayOfEra / leapCycleDays) + (dayOfEra / centuryDays) - (dayOfEra / (DaysPerEra - 1))) / OrdinaryYear;
        var dayOfYear = dayOfEra - ((OrdinaryYear * yearOfEra) + (yearOfEra / LeapPeriod) - (yearOfEra / Century));
        var monthOfYear = ((MonthGroup * dayOfYear) + MonthBias) / GroupDays;
        var month = monthOfYear + March;
        var day = dayOfYear - (((GroupDays * monthOfYear) + MonthBias) / MonthGroup) + 1;
        var wrapsYear = month > MonthsPerYear;
        var year = (era * YearsPerEra) + yearOfEra + (wrapsYear ? 1 : 0);
        month -= wrapsYear ? MonthsPerYear : 0;
        return (year, month, day);
    }

    /// <summary>Finds the length of a month using a representative year of the Gregorian cycle.</summary>
    /// <param name="year">Astronomical year.</param>
    /// <param name="month">One-based month.</param>
    /// <returns>Number of days.</returns>
    internal static int DaysInMonth(long year, int month)
    {
        var representative = (int)(year % YearsPerEra);
        return DateTime.DaysInMonth(representative <= 0 ? representative + YearsPerEra : representative, month);
    }
}
