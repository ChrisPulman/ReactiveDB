// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>An axis with the marks that fit beside it.</summary>
/// <param name="Axis">Visible values.</param>
/// <param name="Ticks">Marks with short text.</param>
internal sealed record ChartScale(ChartAxis Axis, ChartTick[] Ticks)
{
    /// <summary>Height of a line of text.</summary>
    internal const double Line = 16;

    /// <summary>Space between an axis and its text.</summary>
    internal const double Gap = 6;

    /// <summary>Fewest marks of an axis.</summary>
    private const int FewestTicks = 2;

    /// <summary>Number of times that an axis is rounded.</summary>
    private const int Passes = 2;

    /// <summary>Largest share of the width for the names beside a vertical axis.</summary>
    private const double NameShare = 0.32;

    /// <summary>Height for one mark beside a vertical axis.</summary>
    private const double TickHeight = 42;

    /// <summary>Width for one mark of a time axis.</summary>
    private const double TimeWidth = 74;

    /// <summary>Width for one mark of a number axis.</summary>
    private const double NumberWidth = 64;

    /// <summary>Largest width of a name below a chart.</summary>
    private const double LongestName = 110;

    /// <summary>Smallest useful width of a name below a chart.</summary>
    private const double ShortestName = 34;

    /// <summary>One half of a group.</summary>
    private const double Half = 0.5;

    /// <summary>Gets a scale without marks.</summary>
    internal static ChartScale None { get; } = new(new(AxisKind.Number, string.Empty, 0, 1), []);

    /// <summary>Arranges a vertical axis.</summary>
    /// <param name="axis">Values.</param>
    /// <param name="area">Available size of the chart.</param>
    /// <param name="isRounded">Whether the axis may grow to round numbers.</param>
    /// <returns>The scale.</returns>
    internal static ChartScale Beside(ChartAxis axis, Size area, bool isRounded) => axis.Kind is AxisKind.Category
        ? new(axis, Names(axis, Steps(Line, area.Height / axis.Length), area.Width * NameShare))
        : Continuous(axis, Math.Max(FewestTicks, (int)(area.Height / TickHeight)), isRounded);

    /// <summary>Arranges a horizontal axis.</summary>
    /// <param name="axis">Values.</param>
    /// <param name="width">Available width.</param>
    /// <param name="isRounded">Whether the axis may grow to round numbers.</param>
    /// <returns>The scale.</returns>
    internal static ChartScale Below(ChartAxis axis, double width, bool isRounded) => axis.Kind is AxisKind.Category
        ? Names(axis, width)
        : Continuous(axis, Math.Max(FewestTicks, (int)(width / (axis.Kind is AxisKind.Time ? TimeWidth : NumberWidth))), isRounded);

    /// <summary>Measures the widest mark.</summary>
    /// <returns>Width of the text.</returns>
    internal double Widest()
    {
        var widest = 0D;
        foreach (var tick in Ticks)
        {
            widest = Math.Max(widest, ChartFont.Measure(tick.Text, ChartFont.Small).Width);
        }

        return widest;
    }

    /// <summary>Returns the position of a value.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Zero for the first and one for the last visible value.</returns>
    internal double Share(double value) => (value - Axis.Minimum) / Axis.Length;

    /// <summary>Arranges numbers or times.</summary>
    /// <param name="axis">Values.</param>
    /// <param name="count">Marks that fit.</param>
    /// <param name="isRounded">Whether the axis may grow to round numbers.</param>
    /// <returns>The scale.</returns>
    private static ChartScale Continuous(ChartAxis axis, int count, bool isRounded)
    {
        for (var pass = 0; pass < Passes && isRounded && axis.Kind is AxisKind.Number; pass++)
        {
            // A longer axis can need a larger distance between its marks.
            var range = ChartTicks.Round(axis, count);
            axis = axis with { Minimum = range.From, Maximum = range.To };
        }

        return new(axis, ChartTicks.Create(axis.Kind, axis.Minimum, axis.Maximum, count, axis.IsWhole));
    }

    /// <summary>Selects the names that fit below a chart.</summary>
    /// <param name="axis">Axis with names.</param>
    /// <param name="width">Available width.</param>
    /// <returns>All names, or every second, third and so on.</returns>
    private static ChartScale Names(ChartAxis axis, double width)
    {
        var place = width / axis.Length;
        var longest = 0D;
        foreach (var name in axis.Categories)
        {
            longest = longest >= LongestName ? LongestName : Math.Max(longest, ChartFont.Measure(name, ChartFont.Small).Width);
        }

        // Wide groups shorten their names, so that every group keeps one. Dates differ only at their end and stay whole.
        var needed = Math.Min(LongestName, longest) + Gap;
        needed = place >= ShortestName && axis.Step == 0 ? Math.Min(needed, place) : needed;
        return new(axis, Names(axis, Steps(needed, place), Math.Max(needed, place) - Gap));
    }

    /// <summary>Selects names.</summary>
    /// <param name="axis">Axis with names.</param>
    /// <param name="step">Distance between two names.</param>
    /// <param name="width">Largest width of a name.</param>
    /// <returns>The visible names.</returns>
    private static ChartTick[] Names(ChartAxis axis, int step, double width)
    {
        var ticks = new List<ChartTick>();
        var first = (int)Math.Max(0, Math.Ceiling(axis.Minimum + Half));
        first += (step - (first % step)) % step;
        for (var index = first; index < axis.Categories.Length && index <= axis.Maximum - Half; index += step)
        {
            ticks.Add(new(index, ChartFont.Fit(axis.Categories[index], width, ChartFont.Small)));
        }

        return [.. ticks];
    }

    /// <summary>Computes how many groups share one name.</summary>
    /// <param name="needed">Space that a name needs.</param>
    /// <param name="place">Space of one group.</param>
    /// <returns>At least one.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Steps(double needed, double place) => Math.Max(1, (int)Math.Ceiling(needed / place));
}
