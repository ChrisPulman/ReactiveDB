// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Divides time into groups that people use.</summary>
internal static class ChartTime
{
    /// <summary>Days of a week.</summary>
    private const int WeekDays = 7;

    /// <summary>Months of a quarter.</summary>
    private const int QuarterMonths = 3;

    /// <summary>Lengths of the steps in seconds, in the order of <see cref="ChartStep"/>. Months and years are averages.</summary>
    private static readonly double[] Lengths = [0, 1, 60, 3600, 86_400, 604_800, 2_629_746, 7_889_238, 31_556_952];

    /// <summary>Returns the length of a step.</summary>
    /// <param name="step">Step.</param>
    /// <returns>Seconds, which are an average for months and longer steps.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static double Length(ChartStep step) => Lengths[(int)step];

    /// <summary>Chooses the shortest step that does not make too many groups.</summary>
    /// <param name="span">Covered time in seconds.</param>
    /// <param name="maximum">Largest number of groups.</param>
    /// <returns>The step.</returns>
    internal static ChartStep Fit(double span, int maximum)
    {
        for (var step = ChartStep.Second; step < ChartStep.Year; step++)
        {
            if (span / Length(step) < maximum)
            {
                return step;
            }
        }

        return ChartStep.Year;
    }

    /// <summary>Finds the start of the group that contains a time.</summary>
    /// <param name="seconds">Seconds since 1970.</param>
    /// <param name="step">Length of the group.</param>
    /// <returns>The first moment of the group.</returns>
    internal static double Start(double seconds, ChartStep step)
    {
        if (step < ChartStep.Week)
        {
            return Math.Floor(seconds / Length(step)) * Length(step);
        }

        var day = DateOnly.FromDateTime(ChartValue.Time(seconds));
        return ChartValue.Seconds(step switch
        {
            ChartStep.Week => day.DayNumber < WeekDays ? day : day.AddDays(-(((int)day.DayOfWeek + WeekDays - 1) % WeekDays)),
            ChartStep.Month => new(day.Year, day.Month, 1),
            ChartStep.Quarter => new(day.Year, ((day.Month - 1) / QuarterMonths * QuarterMonths) + 1, 1),
            _ => new(day.Year, 1, 1),
        });
    }

    /// <summary>Finds the start of a later group.</summary>
    /// <param name="start">Start of a group in seconds since 1970.</param>
    /// <param name="step">Length of the group.</param>
    /// <param name="count">Groups to move.</param>
    /// <returns>The start, or infinity beyond the last year.</returns>
    internal static double Next(double start, ChartStep step, int count = 1)
    {
        if (step <= ChartStep.Week)
        {
            return start + (Length(step) * count);
        }

        var months = step switch
        {
            ChartStep.Month => 1,
            ChartStep.Quarter => QuarterMonths,
            _ => DateTime.MaxValue.Month,
        };
        var time = ChartValue.Time(start);
        return time.Year + (count * months / DateTime.MaxValue.Month) >= DateTime.MaxValue.Year ? double.PositiveInfinity : (time.AddMonths(months * count) - DateTime.UnixEpoch).TotalSeconds;
    }

    /// <summary>Names the group that starts at a time.</summary>
    /// <param name="seconds">Seconds since 1970.</param>
    /// <param name="step">Length of the group.</param>
    /// <returns>Short text in the order year, month, day.</returns>
    internal static string Name(double seconds, ChartStep step)
    {
        var time = ChartValue.Time(seconds);
        var format = step switch
        {
            ChartStep.Automatic or ChartStep.Second => "yyyy-MM-dd HH:mm:ss",
            ChartStep.Minute or ChartStep.Hour => "yyyy-MM-dd HH:mm",
            ChartStep.Day or ChartStep.Week => "yyyy-MM-dd",
            ChartStep.Month => "yyyy-MM",
            ChartStep.Quarter => $"yyyy' Q{((time.Month - 1) / QuarterMonths) + 1}'",
            _ => "yyyy",
        };
        return time.ToString(format, CultureInfo.InvariantCulture);
    }
}
