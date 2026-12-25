// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Places the parts of a chart in the available space.</summary>
internal sealed class ChartLayout
{
    /// <summary>Space around the chart.</summary>
    private const double Margin = 10;

    /// <summary>Height of a title above the chart.</summary>
    private const double TitleHeight = 24;

    /// <summary>Height below which a chart has no title at its horizontal axis.</summary>
    private const double SmallHeight = 190;

    /// <summary>Height below which a chart shows only its marks and numbers.</summary>
    private const double TinyHeight = 110;

    /// <summary>Space above and below a very low chart.</summary>
    private const double TinyMargin = 2;

    /// <summary>Space beside a very low chart, which holds a dot at the end of the axis.</summary>
    private const double TinySide = 6;

    /// <summary>Initializes a new instance of the <see cref="ChartLayout"/> class.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="frame">Available space and visible part.</param>
    internal ChartLayout(ChartModel model, ChartFrame frame)
    {
        Model = model;
        Frame = frame;
        var isTiny = frame.Size.Height < TinyHeight;
        var area = Inside(frame, isTiny);
        Legend = HasSeriesNames(model.Settings.Kind) ? ChartLegend.Arrange(model.Series, area) : [];
        if (Legend.Length != 0)
        {
            var height = Legend[^1].Area.Bottom - area.Y + ChartScale.Gap;
            area = new(area.X, area.Y + height, area.Width, Math.Max(1, area.Height - height));
        }

        if (model.Settings.Kind is ChartKind.Pie)
        {
            Plot = area;
            return;
        }

        IsHorizontal = model.Settings.Kind is ChartKind.HorizontalBar;
        var (below, beside) = Axes(model, frame.Range);
        VerticalTitle = isTiny ? string.Empty : ChartFont.Fit(beside.Title, area.Width, ChartFont.Small);
        HorizontalTitle = frame.Size.Height < SmallHeight ? string.Empty : ChartFont.Fit(below.Title, area.Width, ChartFont.Small);
        var head = (VerticalTitle.Length == 0 ? 0 : ChartScale.Line) + ChartScale.Gap;
        var foot = (HorizontalTitle.Length == 0 ? 0 : ChartScale.Line) + ChartScale.Line + ChartScale.Gap;
        var size = new Size(area.Width, Math.Max(1, area.Height - head - foot));
        Vertical = ChartScale.Beside(beside, size, !IsHorizontal && model.Settings.Kind is not ChartKind.HeatMap);
        var left = Vertical.Widest() + ChartScale.Gap;
        Plot = new(area.X + left, area.Y + head, Math.Max(1, area.Width - left), size.Height);
        Horizontal = ChartScale.Below(below, Plot.Width, IsHorizontal);
    }

    /// <summary>Gets the chart.</summary>
    internal ChartModel Model { get; }

    /// <summary>Gets the available space.</summary>
    internal ChartFrame Frame { get; }

    /// <summary>Gets the area of the marks.</summary>
    internal Rect Plot { get; }

    /// <summary>Gets the horizontal axis.</summary>
    internal ChartScale Horizontal { get; } = ChartScale.None;

    /// <summary>Gets the vertical axis.</summary>
    internal ChartScale Vertical { get; } = ChartScale.None;

    /// <summary>Gets the title of the horizontal axis.</summary>
    internal string HorizontalTitle { get; } = string.Empty;

    /// <summary>Gets the title of the vertical axis.</summary>
    internal string VerticalTitle { get; } = string.Empty;

    /// <summary>Gets the names of the series.</summary>
    internal (string Text, Rect Area)[] Legend { get; }

    /// <summary>Gets a value indicating whether the bars grow to the right.</summary>
    internal bool IsHorizontal { get; }

    /// <summary>Gets the upper left corner of the title.</summary>
    internal Point TitlePlace { get; } = new(Margin, Margin);

    /// <summary>Gets the upper left corner of the vertical title.</summary>
    internal Point VerticalTitlePlace => new(Margin, Plot.Y - ChartScale.Line - ChartScale.Gap);

    /// <summary>Gets the top of the text below the chart.</summary>
    internal double LabelTop => Plot.Bottom + ChartScale.Gap;

    /// <summary>Gets the top of the title below the chart.</summary>
    internal double HorizontalTitleTop => LabelTop + ChartScale.Line;

    /// <summary>Gets the right end of the text beside the chart.</summary>
    internal double LabelRight => Plot.X - ChartScale.Gap;

    /// <summary>Finds a place on the horizontal axis.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Distance from the left edge.</returns>
    internal double X(double value) => Plot.X + (Horizontal.Share(value) * Plot.Width);

    /// <summary>Finds a place on the vertical axis.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Distance from the top edge. Names run from top to bottom, numbers from bottom to top.</returns>
    internal double Y(double value) =>
        Vertical.Axis.Kind is AxisKind.Category ? Plot.Y + (Vertical.Share(value) * Plot.Height) : Plot.Bottom - (Vertical.Share(value) * Plot.Height);

    /// <summary>Finds the value of the horizontal axis below a position.</summary>
    /// <param name="x">Distance from the left edge.</param>
    /// <returns>The value, limited to the axis.</returns>
    internal double Value(double x) => Horizontal.Axis.Minimum + (Math.Clamp((x - Plot.X) / Plot.Width, 0, 1) * Horizontal.Axis.Length);

    /// <summary>Finds the area below the title.</summary>
    /// <param name="frame">Available space.</param>
    /// <param name="isTiny">Whether the chart is very low.</param>
    /// <returns>The area for the legend, the axes and the marks.</returns>
    private static Rect Inside(ChartFrame frame, bool isTiny)
    {
        var (side, space) = isTiny ? (TinySide, TinyMargin) : (Margin, Margin);
        var top = space + (frame.Title is null ? 0 : TitleHeight);
        return new(side, top, Math.Max(1, frame.Size.Width - side - side), Math.Max(1, frame.Size.Height - top - space));
    }

    /// <summary>Finds the axis below and the axis beside a chart.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="range">Visible part, or null for all of it.</param>
    /// <returns>The axes.</returns>
    private static (ChartAxis Below, ChartAxis Beside) Axes(ChartModel model, ChartRange? range)
    {
        var x = range is { } part ? model.X with { Minimum = part.From, Maximum = part.To } : model.X;
        return model.Settings.Kind is ChartKind.HorizontalBar ? (model.Y, x) : (x, model.Y);
    }

    /// <summary>Determines whether the colors of a chart stand for series.</summary>
    /// <param name="kind">Kind of chart.</param>
    /// <returns><see langword="true"/> when the chart needs a legend for two series.</returns>
    private static bool HasSeriesNames(ChartKind kind) => kind is not (ChartKind.Pie or ChartKind.HeatMap or ChartKind.BoxPlot or ChartKind.Histogram);
}
