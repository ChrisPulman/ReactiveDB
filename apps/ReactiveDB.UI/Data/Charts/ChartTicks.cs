// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Chooses round values for the marks beside an axis.</summary>
internal static class ChartTicks
{
    /// <summary>Largest value written in full. Longer axes use K, M and B.</summary>
    private const double LongestNumber = 10_000;

    /// <summary>Base of the decimal system.</summary>
    private const double Ten = 10;

    /// <summary>Tolerance for rounding at the end of an axis.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>Share of additional marks that still fit, because months and years differ in length.</summary>
    private const double Slack = 1.1;

    /// <summary>Most marks on one axis.</summary>
    private const int Maximum = 100;

    /// <summary>Digits of a second that the calculation keeps.</summary>
    private const int FractionDigits = 6;

    /// <summary>Round factors of a power of ten.</summary>
    private static readonly double[] Factors = [1, 2, 2.5, 5, 10];

    /// <summary>Units of large numbers.</summary>
    private static readonly (double Size, string Name)[] Units = [(1e12, "T"), (1e9, "B"), (1e6, "M"), (1e3, "K")];

    /// <summary>Distances between times.</summary>
    private static readonly (ChartStep Step, int Count)[] Distances =
    [
        (ChartStep.Second, 1), (ChartStep.Second, 5), (ChartStep.Second, 15), (ChartStep.Second, 30),
        (ChartStep.Minute, 1), (ChartStep.Minute, 5), (ChartStep.Minute, 15), (ChartStep.Minute, 30),
        (ChartStep.Hour, 1), (ChartStep.Hour, 3), (ChartStep.Hour, 6), (ChartStep.Hour, 12),
        (ChartStep.Day, 1), (ChartStep.Day, 2), (ChartStep.Week, 1), (ChartStep.Week, 2),
        (ChartStep.Month, 1), (ChartStep.Quarter, 1), (ChartStep.Quarter, 2),
        (ChartStep.Year, 1), (ChartStep.Year, 2), (ChartStep.Year, 5), (ChartStep.Year, 10), (ChartStep.Year, 20), (ChartStep.Year, 50), (ChartStep.Year, 100), (ChartStep.Year, 500),
    ];

    /// <summary>Creates the marks of an axis.</summary>
    /// <param name="kind">Kind of a continuous axis.</param>
    /// <param name="minimum">First visible value.</param>
    /// <param name="maximum">Last visible value.</param>
    /// <param name="count">Marks that fit.</param>
    /// <param name="isWhole">Whether fractions have no meaning.</param>
    /// <returns>Values and their text.</returns>
    internal static ChartTick[] Create(AxisKind kind, double minimum, double maximum, int count, bool isWhole = false) =>
        kind is AxisKind.Time && maximum - minimum >= Math.Max(1, count)
            ? Times(minimum, maximum, count)
            : Numbers(minimum, maximum, Distance(maximum - minimum, count, isWhole), kind is AxisKind.Time);

    /// <summary>Chooses a round distance.</summary>
    /// <param name="length">Covered length.</param>
    /// <param name="count">Largest number of parts.</param>
    /// <param name="isWhole">Whether fractions have no meaning.</param>
    /// <returns>A distance such as 1, 2, 2.5 or 5 times a power of ten.</returns>
    internal static double Distance(double length, int count, bool isWhole = false)
    {
        var rough = length / Math.Max(1, count);
        if (rough <= 0 || !double.IsFinite(rough) || (isWhole && rough <= 1))
        {
            return 1;
        }

        var power = Math.Pow(Ten, Math.Floor(Math.Log10(rough)));
        foreach (var factor in Factors)
        {
            if (factor * power >= rough * (1 - Tolerance) && (!isWhole || double.IsInteger(factor * power)))
            {
                return factor * power;
            }
        }

        return Ten * power;
    }

    /// <summary>Extends an axis of numbers to round values.</summary>
    /// <param name="axis">Axis.</param>
    /// <param name="count">Marks that fit.</param>
    /// <returns>The first and the last value.</returns>
    internal static ChartRange Round(ChartAxis axis, int count)
    {
        var distance = Distance(axis.Length, count, axis.IsWhole);
        return new(Math.Floor((axis.Minimum / distance) + Tolerance) * distance, Math.Ceiling((axis.Maximum / distance) - Tolerance) * distance);
    }

    /// <summary>Writes a number for a tooltip.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Up to six significant digits after a separator for thousands.</returns>
    internal static string Full(double value)
    {
        const double small = 0.0001;
        const double huge = 1e15;
        var size = Math.Abs(value);
        return size switch
        {
            0 => "0",
            < small or >= huge => value.ToString("0.###E+0", CultureInfo.CurrentCulture),
            >= Maximum => value.ToString("#,##0.##", CultureInfo.CurrentCulture),
            >= 1 => value.ToString("0.####", CultureInfo.CurrentCulture),
            _ => value.ToString("0.######", CultureInfo.CurrentCulture),
        };
    }

    /// <summary>Writes a number in little space.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Text such as <c>12.9K</c>.</returns>
    internal static string Short(double value)
    {
        if (Math.Abs(value) < LongestNumber)
        {
            return Full(value);
        }

        var (unit, name) = Array.Find(Units, entry => Math.Abs(value) >= entry.Size);
        return $"{(value / unit).ToString("#,##0.#", CultureInfo.CurrentCulture)}{name}";
    }

    /// <summary>Writes a value of an axis for a tooltip.</summary>
    /// <param name="axis">Axis.</param>
    /// <param name="value">Value or group.</param>
    /// <returns>Display text.</returns>
    internal static string Text(ChartAxis axis, double value)
    {
        if (axis.Kind is AxisKind.Category)
        {
            var index = (int)Math.Round(value);
            return index >= 0 && index < axis.Categories.Length ? axis.Categories[index] : string.Empty;
        }

        return axis.Kind is AxisKind.Time ? Moment(value) : Full(value);
    }

    /// <summary>Creates marks for numbers.</summary>
    /// <param name="minimum">First visible value.</param>
    /// <param name="maximum">Last visible value.</param>
    /// <param name="distance">Distance between the marks.</param>
    /// <param name="isTime">Whether the numbers are parts of a second.</param>
    /// <returns>The marks.</returns>
    private static ChartTick[] Numbers(double minimum, double maximum, double distance, bool isTime)
    {
        var first = Math.Ceiling((minimum / distance) - Tolerance);
        var last = Math.Min(first + Maximum, Math.Floor((maximum / distance) + Tolerance));
        var ticks = new List<ChartTick>();
        for (var step = first; step <= last; step++)
        {
            var value = step * distance;
            ticks.Add(new(value, isTime ? ChartValue.Time(value).ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) : Number(value, distance, Math.Max(Math.Abs(minimum), Math.Abs(maximum)))));
        }

        return [.. ticks];
    }

    /// <summary>Writes a round number.</summary>
    /// <param name="value">Number.</param>
    /// <param name="distance">Distance between the marks.</param>
    /// <param name="largest">Largest number on the axis.</param>
    /// <returns>Short text. All marks of an axis have the same unit.</returns>
    private static string Number(double value, double distance, double largest)
    {
        if (value == 0)
        {
            return "0";
        }

        if (largest >= LongestNumber && distance >= 1)
        {
            var (size, name) = Array.Find(Units, unit => largest >= unit.Size);
            return $"{(value / size).ToString("#,##0.###", CultureInfo.CurrentCulture)}{name}";
        }

        const double tiny = 0.00001;
        if (distance < tiny)
        {
            return value.ToString("0.##E+0", CultureInfo.CurrentCulture);
        }

        var digits = Math.Max(0, (int)Math.Ceiling(-Math.Log10(distance)));
        return Math.Round(value, Math.Min(digits + 1, (int)Ten)).ToString("#,##0.######", CultureInfo.CurrentCulture);
    }

    /// <summary>Creates marks for times.</summary>
    /// <param name="minimum">First visible time.</param>
    /// <param name="maximum">Last visible time.</param>
    /// <param name="count">Marks that fit.</param>
    /// <returns>The marks.</returns>
    private static ChartTick[] Times(double minimum, double maximum, int count)
    {
        var fit = Array.FindIndex(Distances, distance => (maximum - minimum) / (ChartTime.Length(distance.Step) * distance.Count) <= count * Slack);
        var (step, length) = Distances[fit < 0 ? ^1 : fit];
        var ticks = new List<ChartTick>();
        var day = long.MinValue;
        for (var place = First(minimum, step, length); place <= maximum && ticks.Count < Maximum; place = ChartTime.Next(place, step, length))
        {
            if (place < minimum)
            {
                continue;
            }

            var current = (long)ChartTime.Start(place, ChartStep.Day);
            ticks.Add(new(place, Name(ChartValue.Time(place), step, current != day)));
            day = current;
        }

        return [.. ticks];
    }

    /// <summary>Finds the first round time.</summary>
    /// <param name="minimum">First visible time.</param>
    /// <param name="step">Unit.</param>
    /// <param name="count">Units between two marks.</param>
    /// <returns>A time that is not after the first visible one by more than one distance.</returns>
    private static double First(double minimum, ChartStep step, int count)
    {
        if (step < ChartStep.Day)
        {
            var length = ChartTime.Length(step) * count;
            return Math.Floor(minimum / length) * length;
        }

        var start = ChartValue.Time(ChartTime.Start(minimum, step));
        return step switch
        {
            ChartStep.Year => ChartValue.Seconds(new DateOnly(Math.Max(1, start.Year / count * count), 1, 1)),
            ChartStep.Quarter when count > 1 => ChartTime.Start(minimum, ChartStep.Year),
            _ => ChartTime.Start(minimum, step),
        };
    }

    /// <summary>Names a time beside an axis.</summary>
    /// <param name="time">Time.</param>
    /// <param name="step">Unit between two marks.</param>
    /// <param name="isNewDay">Whether the previous mark was on another day.</param>
    /// <returns>Only the parts that differ between the marks.</returns>
    private static string Name(DateTime time, ChartStep step, bool isNewDay)
    {
        var format = step switch
        {
            ChartStep.Year => "yyyy",
            ChartStep.Quarter or ChartStep.Month => time.Month == 1 ? "yyyy" : "MMM",
            _ when isNewDay => "d MMM",
            ChartStep.Second => "HH:mm:ss",
            _ => "HH:mm",
        };
        return time.ToString(format, CultureInfo.CurrentCulture);
    }

    /// <summary>Writes a time for a tooltip.</summary>
    /// <param name="seconds">Seconds since 1970.</param>
    /// <returns>A date, with the time when it is not midnight.</returns>
    private static string Moment(double seconds)
    {
        var time = ChartValue.Time(Math.Round(seconds, FractionDigits));
        var clock = TimeOnly.FromDateTime(time);
        var format = clock switch
        {
            { Ticks: 0 } => "d MMM yyyy",
            { Millisecond: 0 } => "d MMM yyyy HH:mm:ss",
            _ => "d MMM yyyy HH:mm:ss.fff",
        };
        return time.ToString(format, CultureInfo.CurrentCulture);
    }
}
