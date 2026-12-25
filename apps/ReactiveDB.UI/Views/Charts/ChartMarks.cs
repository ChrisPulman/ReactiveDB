// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Computes the place of every mark and finds the mark below a position.</summary>
/// <param name="layout">Arranged chart.</param>
internal sealed class ChartMarks(ChartLayout layout)
{
    /// <summary>Share of a group that its bars fill.</summary>
    private const double GroupShare = 0.76;

    /// <summary>Largest width of a bar.</summary>
    private const double WidestBar = 40;

    /// <summary>Space between two bars.</summary>
    private const double BarGap = 2;

    /// <summary>Largest width of a box.</summary>
    private const double WidestBox = 46;

    /// <summary>One half of a length.</summary>
    private const double Half = 0.5;

    /// <summary>Weight of a distance across the axis when the marks have an order along it.</summary>
    private const double AcrossWeight = 0.001;

    /// <summary>Slices of a donut, or null for another chart.</summary>
    private readonly PieShape? _pie = layout.Model.Settings.Kind is ChartKind.Pie ? new(layout) : null;

    /// <summary>Gets the slices of a donut.</summary>
    internal PieShape Pie => _pie ?? throw new InvalidOperationException("Only a donut has slices.");

    /// <summary>Computes the area of a mark.</summary>
    /// <param name="hit">Mark.</param>
    /// <returns>Its area. A dot has no width and height.</returns>
    internal Rect Area(ChartHit hit)
    {
        var point = layout.Model.Series[hit.Series].Points[hit.Index];
        return layout.Model.Settings.Kind switch
        {
            ChartKind.Bar or ChartKind.HorizontalBar => Bar(hit, point),
            ChartKind.Histogram => Span(layout.X(point.Low), layout.X(point.High), layout.Y(0), layout.Y(point.Y)),
            ChartKind.HeatMap => Cell(point),
            ChartKind.BoxPlot => Box(point),
            ChartKind.Pie => new(Pie.Center, default(Size)),
            _ => new(layout.X(point.X), layout.Y(layout.Model.Settings.IsStacked ? ChartStack.Extent(layout.Model, hit.Series, hit.Index).To : point.Y), 0, 0),
        };
    }

    /// <summary>Finds the mark for a pointer.</summary>
    /// <param name="point">Position.</param>
    /// <returns>The nearest visible mark, or null.</returns>
    internal ChartHit? Find(Point point)
    {
        if (_pie is not null)
        {
            var slice = _pie.Find(point);
            return slice < 0 ? null : new(0, slice);
        }

        ChartHit? best = null;
        var shortest = double.PositiveInfinity;
        for (var series = 0; series < layout.Model.Series.Length; series++)
        {
            var points = layout.Model.Series[series].Points;
            for (var index = 0; index < points.Length; index++)
            {
                var hit = new ChartHit(series, index);
                var distance = points[index].IsFilled ? Distance(Area(hit), point) : double.PositiveInfinity;
                if (distance < shortest)
                {
                    (best, shortest) = (hit, distance);
                }
            }
        }

        return best;
    }

    /// <summary>Creates an area from two corners.</summary>
    /// <param name="left">One side.</param>
    /// <param name="right">Other side.</param>
    /// <param name="top">One end.</param>
    /// <param name="bottom">Other end.</param>
    /// <returns>The area, with a small space to its neighbors.</returns>
    private static Rect Span(double left, double right, double top, double bottom)
    {
        var gap = Math.Abs(right - left) > BarGap / Half ? BarGap * Half : 0;
        var area = new Rect(new Point(left, top), new Point(right, bottom)).Normalize();
        return new(area.X + gap, area.Y, Math.Max(1, area.Width - gap - gap), area.Height);
    }

    /// <summary>Measures the distance to a mark.</summary>
    /// <param name="area">Mark.</param>
    /// <param name="point">Position.</param>
    /// <returns>A smaller number for a better match, and infinity for a hidden mark. Marks with an order only need the right place along the axis.</returns>
    private double Distance(in Rect area, Point point)
    {
        if (area.Right < layout.Plot.X || area.X > layout.Plot.Right)
        {
            return double.PositiveInfinity;
        }

        var x = Math.Max(0, Math.Max(area.X - point.X, point.X - area.Right));
        var y = Math.Max(0, Math.Max(area.Y - point.Y, point.Y - area.Bottom));
        return layout.Model.Settings.Kind switch
        {
            ChartKind.Scatter or ChartKind.HeatMap => (x * x) + (y * y),
            ChartKind.HorizontalBar => y + (x * AcrossWeight),
            _ => x + (y * AcrossWeight),
        };
    }

    /// <summary>Computes a bar.</summary>
    /// <param name="hit">Mark.</param>
    /// <param name="point">Value.</param>
    /// <returns>Its area from zero to the value, or from the previous part of a stack.</returns>
    private Rect Bar(ChartHit hit, in ChartPoint point)
    {
        var model = layout.Model;
        var (from, to) = ChartStack.Extent(model, hit.Series, hit.Index);
        var group = (layout.IsHorizontal ? layout.Plot.Height : layout.Plot.Width) / (layout.IsHorizontal ? layout.Vertical : layout.Horizontal).Axis.Length;
        var count = model.Settings.IsStacked ? 1 : model.Series.Length;
        var gap = group * GroupShare / count > BarGap / Half ? BarGap : 0;
        var width = Math.Max(1, Math.Min(WidestBar, (group * GroupShare / count) - gap));
        var position = model.Settings.IsStacked ? 0 : hit.Series;
        var offset = ((position - (count * Half)) * (width + gap)) + (gap * Half);
        if (layout.IsHorizontal)
        {
            var (left, right) = (layout.X(Math.Min(from, to)), layout.X(Math.Max(from, to)));
            return new(left, layout.Y(point.X) + offset, Math.Max(0, right - left), width);
        }

        var (top, bottom) = (layout.Y(Math.Max(from, to)), layout.Y(Math.Min(from, to)));
        return new(layout.X(point.X) + offset, top, width, Math.Max(0, bottom - top));
    }

    /// <summary>Computes a cell of a heat map.</summary>
    /// <param name="point">Cell.</param>
    /// <returns>Its area with a small space to its neighbors.</returns>
    private Rect Cell(in ChartPoint point)
    {
        var (x, y) = (layout.Horizontal.Axis, layout.Vertical.Axis);
        var (left, right) = x.Kind is AxisKind.Category ? (point.X - Half, point.X + Half) : (point.X, point.X + x.Step);
        var (top, bottom) = y.Kind is AxisKind.Category ? (point.Y - Half, point.Y + Half) : (point.Y, point.Y + y.Step);
        var area = Span(layout.X(left), layout.X(right), layout.Y(top), layout.Y(bottom));
        var gap = area.Height > BarGap / Half ? 1 : 0;
        return new(area.X, area.Y + (gap * Half), area.Width, Math.Max(1, area.Height - gap));
    }

    /// <summary>Computes a box with its whiskers.</summary>
    /// <param name="point">Group.</param>
    /// <returns>The area from the smallest to the largest value.</returns>
    private Rect Box(in ChartPoint point)
    {
        var width = Math.Min(WidestBox, layout.Plot.Width / layout.Horizontal.Axis.Length * GroupShare);
        var top = layout.Y(point.High);
        return new(layout.X(point.X) - (width * Half), top, width, Math.Max(0, layout.Y(point.Low) - top));
    }
}
