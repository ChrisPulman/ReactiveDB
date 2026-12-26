// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Describes a chart and its marks in words.</summary>
internal static class ChartInfo
{
    /// <summary>Label of the smallest value.</summary>
    private const string Smallest = "Smallest";

    /// <summary>Label of the largest value.</summary>
    private const string Largest = "Largest";

    /// <summary>Label of a number of rows.</summary>
    private const string Rows = "Rows";

    /// <summary>Names a chart.</summary>
    /// <param name="model">Chart.</param>
    /// <returns>Text such as <c>Sum of amount by month</c>.</returns>
    internal static string Title(ChartModel model)
    {
        var settings = model.Settings;
        var by = settings.Split is null ? string.Empty : $" and {settings.Split}";
        return settings.Kind switch
        {
            ChartKind.Histogram => $"Distribution of {model.X.Title}",
            ChartKind.HeatMap => $"{(model.Series is [var only, ..] ? only.Name : Rows)} by {model.X.Title} and {model.Y.Title}",
            _ when model.X.Title.Length == 0 => model.Y.Title,
            _ => $"{model.Y.Title} by {model.X.Title}{by}",
        };
    }

    /// <summary>Describes a chart for people who cannot see it.</summary>
    /// <param name="model">Chart.</param>
    /// <returns>Kind, title, size and range of the values.</returns>
    internal static string Describe(ChartModel model)
    {
        var hits = Filled(model);
        var text = $"{ChartText.Name(model.Settings.Kind)} chart, {Title(model)}";
        if (hits.Count == 0)
        {
            return $"{text}, no values";
        }

        var smallest = hits.MinBy(hit => Value(model, hit));
        var largest = hits.MaxBy(hit => Value(model, hit));
        var lines = model.Series.Length > 1 ? $", {model.Series.Length} series" : string.Empty;
        var range = $"smallest {ChartTicks.Full(Value(model, smallest))} at {Place(model, smallest)}, largest {ChartTicks.Full(Value(model, largest))} at {Place(model, largest)}";
        return $"{text}{lines}, {StatusText.Count(hits.Count, "point")}, {range}";
    }

    /// <summary>Describes one mark for people who cannot see it.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="hit">Mark.</param>
    /// <returns>Place and value.</returns>
    internal static string Describe(ChartModel model, ChartHit hit)
    {
        var lines = Lines(model, hit);
        var parts = new string[lines.Count];
        for (var index = 0; index < parts.Length; index++)
        {
            parts[index] = $"{lines[index].Name} {lines[index].Value}";
        }

        return $"{Place(model, hit)}: {string.Join(", ", parts)}";
    }

    /// <summary>Names the place of a mark.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="hit">Mark.</param>
    /// <returns>A group, a moment, a number or a range.</returns>
    internal static string Place(ChartModel model, ChartHit hit)
    {
        var point = model.Series[hit.Series].Points[hit.Index];
        return model.Settings.Kind switch
        {
            ChartKind.Histogram => $"{ChartTicks.Text(model.X, point.Low)} – {ChartTicks.Text(model.X, point.High)}",
            ChartKind.HeatMap => $"{Cell(model.X, point.X)}, {Cell(model.Y, point.Y)}",
            _ => ChartTicks.Text(model.X, point.X),
        };
    }

    /// <summary>Lists the values at a mark.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="hit">Mark.</param>
    /// <returns>Series with a color, or -1, its name and the value.</returns>
    internal static List<(int Series, string Name, string Value)> Lines(ChartModel model, ChartHit hit)
    {
        var point = model.Series[hit.Series].Points[hit.Index];
        var name = model.Series[hit.Series].Name;
        switch (model.Settings.Kind)
        {
            case ChartKind.HeatMap:
            {
                return point.Count > 1 && name != Rows ? [(-1, name, ChartTicks.Full(point.High)), (-1, Rows, $"{point.Count:N0}")] : [(-1, name, ChartTicks.Full(point.High))];
            }

            case ChartKind.BoxPlot:
            {
                return
                [
                    (-1, Largest, ChartTicks.Full(point.High)),
                    (-1, "Upper quartile", ChartTicks.Full(point.Upper)),
                    (-1, "Median", ChartTicks.Full(point.Y)),
                    (-1, "Lower quartile", ChartTicks.Full(point.Lower)),
                    (-1, Smallest, ChartTicks.Full(point.Low)),
                    (-1, Rows, $"{point.Count:N0}"),
                ];
            }

            case ChartKind.Pie:
            {
                return [(hit.Index, name, ChartTicks.Full(point.Y)), (-1, "Share", Share(model, point.Y))];
            }

            case ChartKind.Scatter:
            {
                return [(hit.Series, name, ChartTicks.Full(point.Y))];
            }

            default:
            {
                return Together(model, point.X);
            }
        }
    }

    /// <summary>Finds the mark of the same group, moment or number in a chart of other rows.</summary>
    /// <param name="earlier">Chart with the mark.</param>
    /// <param name="hit">Mark.</param>
    /// <param name="model">Chart of the other rows.</param>
    /// <returns>The mark, or null when nothing has the same place or the chart shows something else.</returns>
    internal static ChartHit? Find(ChartModel earlier, ChartHit hit, ChartModel model)
    {
        if (earlier.Settings.Kind != model.Settings.Kind || earlier.X.Title != model.X.Title)
        {
            return null;
        }

        var present = earlier.Series[hit.Series];
        var series = Array.FindIndex(model.Series, other => other.Name == present.Name);
        var index = series < 0 ? -1 : IndexOf(earlier, hit, model, model.Series[series].Points);
        return index < 0 ? null : new(series, index);
    }

    /// <summary>Finds the mark at the place of an earlier one. When there are several, the one with the nearest position in the series counts.</summary>
    /// <param name="earlier">Chart with the mark.</param>
    /// <param name="hit">Mark.</param>
    /// <param name="model">Chart of the other rows.</param>
    /// <param name="points">Marks of its series with the same name.</param>
    /// <returns>The position, or a negative number.</returns>
    private static int IndexOf(ChartModel earlier, ChartHit hit, ChartModel model, ChartPoint[] points)
    {
        // Cells and dots have a place on both axes.
        var isFlat = model.Settings.Kind is not (ChartKind.HeatMap or ChartKind.Scatter);
        var place = earlier.Series[hit.Series].Points[hit.Index];
        var found = -1;
        for (var index = 0; index < points.Length; index++)
        {
            var isSame = IsSame(earlier.X, place.X, model.X, points[index].X) && (isFlat || IsSame(earlier.Y, place.Y, model.Y, points[index].Y));
            if (isSame && (found < 0 || Math.Abs(index - hit.Index) < Math.Abs(found - hit.Index)))
            {
                found = index;
            }
        }

        return found;
    }

    /// <summary>Compares places on the axes of two charts. A group can have another position.</summary>
    /// <param name="earlier">Axis of the first chart.</param>
    /// <param name="first">Place on the axis of the first chart.</param>
    /// <param name="later">Axis of the second chart.</param>
    /// <param name="second">Place on the axis of the second chart.</param>
    /// <returns>Whether both mean the same.</returns>
    private static bool IsSame(ChartAxis earlier, double first, ChartAxis later, double second) =>
        earlier.Kind == later.Kind && (later.Kind is AxisKind.Category ? ChartTicks.Text(earlier, first) == ChartTicks.Text(later, second) : Math.Abs(first - second) <= double.Epsilon);

    /// <summary>Lists the marks with a value.</summary>
    /// <param name="model">Chart.</param>
    /// <returns>Marks in the order of the series.</returns>
    private static List<ChartHit> Filled(ChartModel model)
    {
        var hits = new List<ChartHit>();
        for (var series = 0; series < model.Series.Length; series++)
        {
            for (var index = 0; index < model.Series[series].Points.Length; index++)
            {
                if (model.Series[series].Points[index].IsFilled)
                {
                    hits.Add(new(series, index));
                }
            }
        }

        return hits;
    }

    /// <summary>Lists the values of all series at the same place.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="place">Place on the horizontal axis.</param>
    /// <returns>Series, name and value.</returns>
    private static List<(int Series, string Name, string Value)> Together(ChartModel model, double place)
    {
        var lines = new List<(int Series, string Name, string Value)>();
        for (var series = 0; series < model.Series.Length; series++)
        {
            var index = Array.FindIndex(model.Series[series].Points, point => point.X >= place);
            if (index < 0 || model.Series[series].Points[index] is not { IsFilled: true } point || point.X > place)
            {
                continue;
            }

            lines.Add((series, model.Series[series].Name, ChartTicks.Full(point.Y)));
            if (!model.IsCondensed || model.Series.Length > 1 || model.Settings.Kind is ChartKind.Histogram)
            {
                continue;
            }

            lines.Add((-1, Largest, ChartTicks.Full(point.High)));
            lines.Add((-1, Smallest, ChartTicks.Full(point.Low)));
            lines.Add((-1, Rows, $"{point.Count:N0}"));
        }

        return lines;
    }

    /// <summary>Returns the value of a mark.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="hit">Mark.</param>
    /// <returns>The value that its size or color shows.</returns>
    private static double Value(ChartModel model, ChartHit hit)
    {
        var point = model.Series[hit.Series].Points[hit.Index];
        return model.Settings.Kind is ChartKind.HeatMap ? point.High : point.Y;
    }

    /// <summary>Names one side of a cell.</summary>
    /// <param name="axis">Axis.</param>
    /// <param name="value">Position or lower limit.</param>
    /// <returns>A name or a range.</returns>
    private static string Cell(ChartAxis axis, double value) =>
        axis.Kind is AxisKind.Category ? ChartTicks.Text(axis, value) : $"{ChartTicks.Text(axis, value)} – {ChartTicks.Text(axis, value + axis.Step)}";

    /// <summary>Computes the share of a part.</summary>
    /// <param name="model">Donut.</param>
    /// <param name="value">Part.</param>
    /// <returns>A percentage.</returns>
    private static string Share(ChartModel model, double value)
    {
        var total = 0D;
        foreach (var point in model.Series[0].Points)
        {
            total += Math.Max(0, double.IsNaN(point.Y) ? 0 : point.Y);
        }

        return (total > 0 ? Math.Max(0, value) / total : 0).ToString("0.0%", CultureInfo.CurrentCulture);
    }
}
