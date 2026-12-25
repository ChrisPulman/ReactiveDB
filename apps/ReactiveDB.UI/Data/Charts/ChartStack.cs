// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Places the values of several series on top of each other.</summary>
internal static class ChartStack
{
    /// <summary>Creates the axis of the values.</summary>
    /// <param name="title">What the values are.</param>
    /// <param name="series">Marks with one position for each group.</param>
    /// <param name="settings">Settings.</param>
    /// <returns>The axis. It contains zero when the length of a mark shows its value.</returns>
    internal static ChartAxis Axis(string title, ChartSeries[] series, ChartSettings settings)
    {
        var domain = new ChartDomain();
        var count = series.Length == 0 ? 0 : series[0].Points.Length;
        for (var index = 0; index < count; index++)
        {
            if (settings.IsStacked)
            {
                AddStack(domain, series, index);
                continue;
            }

            foreach (var entry in series)
            {
                domain.Add(entry.Points[index].Y);
            }
        }

        return domain.Axis(AxisKind.Number, title, settings.Kind is not ChartKind.Line) with { IsWhole = settings.Aggregate is ChartAggregate.Count };
    }

    /// <summary>Finds the start and end of a mark.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="series">Series.</param>
    /// <param name="index">Position in the series.</param>
    /// <returns>The value where the mark starts and the value where it ends.</returns>
    internal static (double From, double To) Extent(ChartModel model, int series, int index)
    {
        var value = model.Series[series].Points[index].Y;
        value = double.IsNaN(value) && model.Settings.IsStacked ? 0 : value;
        if (!model.Settings.IsStacked)
        {
            return (0, value);
        }

        var from = 0D;
        for (var other = 0; other < series; other++)
        {
            var below = model.Series[other].Points[index].Y;
            from += !double.IsNaN(below) && below < 0 == value < 0 ? below : 0;
        }

        return (from, from + value);
    }

    /// <summary>Adds the ends of the marks above and below zero.</summary>
    /// <param name="domain">Receives the ends.</param>
    /// <param name="series">Marks.</param>
    /// <param name="index">Position of the group.</param>
    private static void AddStack(ChartDomain domain, ChartSeries[] series, int index)
    {
        var (below, above) = (0D, 0D);
        foreach (var entry in series)
        {
            var value = entry.Points[index].Y;
            below += value < 0 ? value : 0;
            above += value > 0 ? value : 0;
        }

        domain.Add(below);
        domain.Add(above);
    }
}
