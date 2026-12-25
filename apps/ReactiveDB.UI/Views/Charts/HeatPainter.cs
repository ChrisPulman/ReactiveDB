// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws colored cells and the scale of their colors.</summary>
internal static class HeatPainter
{
    /// <summary>Number of colors in the scale.</summary>
    private const int Steps = 24;

    /// <summary>Width of one color in the scale.</summary>
    private const double StepWidth = 4;

    /// <summary>Height of the scale.</summary>
    private const double Height = 10;

    /// <summary>Space between the scale and its text.</summary>
    private const double Gap = 6;

    /// <summary>Radius of the corners of a cell.</summary>
    private const double Radius = 2;

    /// <summary>One half of a length.</summary>
    private const double Half = 0.5;

    /// <summary>Draws the cells.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="marks">Places of the marks.</param>
    /// <param name="theme">Colors.</param>
    internal static void Paint(IChartCanvas canvas, ChartLayout layout, ChartMarks marks, ChartTheme theme)
    {
        if (layout.Model.Series is not [var series, ..])
        {
            return;
        }

        var range = Range(series);
        for (var index = 0; index < series.Points.Length; index++)
        {
            canvas.Rectangle(marks.Area(new(0, index)), theme.Heat(Share(series.Points[index].High, range)), Radius);
        }
    }

    /// <summary>Draws the meaning of the colors above the cells.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="theme">Colors.</param>
    internal static void Scale(IChartCanvas canvas, ChartLayout layout, ChartTheme theme)
    {
        if (layout.Model.Series is not [var series, ..] || series.Points.Length == 0)
        {
            return;
        }

        var range = Range(series);
        var (low, high) = ($"{series.Name}  {ChartTicks.Short(range.From)}", ChartTicks.Short(range.To));
        var (first, last) = (ChartFont.Measure(low, ChartFont.Small), ChartFont.Measure(high, ChartFont.Small));
        var top = layout.VerticalTitlePlace.Y;
        var right = layout.Frame.Size.Width - layout.VerticalTitlePlace.X;
        var left = right - last.Width - Gap - (Steps * StepWidth);
        if (left - Gap - first.Width < layout.VerticalTitlePlace.X + ChartFont.Measure(layout.VerticalTitle, ChartFont.Small).Width + Gap)
        {
            return;
        }

        canvas.Text(low, new(left - Gap - first.Width, top), theme.Muted, ChartFont.Small);
        canvas.Text(high, new(right - last.Width, top), theme.Muted, ChartFont.Small);
        for (var step = 0; step < Steps; step++)
        {
            canvas.Rectangle(new(left + (step * StepWidth), top + ((first.Height - Height) * Half), StepWidth, Height), theme.Heat(step / (Steps - 1D)));
        }
    }

    /// <summary>Finds the smallest and the largest value.</summary>
    /// <param name="series">Cells.</param>
    /// <returns>The range, which starts at zero for numbers above zero.</returns>
    private static ChartRange Range(ChartSeries series)
    {
        var domain = new ChartDomain();
        foreach (var point in series.Points)
        {
            domain.Add(point.High);
        }

        return domain.Range is { } range ? range with { From = Math.Min(0, range.From) } : new(0, 1);
    }

    /// <summary>Returns the position of a value on the scale.</summary>
    /// <param name="value">Value.</param>
    /// <param name="range">Scale.</param>
    /// <returns>A share between zero and one.</returns>
    private static double Share(double value, ChartRange range) => range.Length > 0 ? (value - range.From) / range.Length : 1;
}
