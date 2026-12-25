// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Places the slices of a donut and the list of its parts.</summary>
internal sealed class PieShape
{
    /// <summary>Height of a row in the list.</summary>
    internal const double Row = 20;

    /// <summary>Size of the hole as a share of the donut.</summary>
    private const double Hole = 0.62;

    /// <summary>Width below which the list is under the donut.</summary>
    private const double NarrowWidth = 330;

    /// <summary>Largest share of the width for the donut.</summary>
    private const double WidthShare = 0.45;

    /// <summary>Largest radius.</summary>
    private const double LargestRadius = 150;

    /// <summary>Space between the donut and the list.</summary>
    private const double Space = 24;

    /// <summary>Largest width of the list.</summary>
    private const double ListWidth = 340;

    /// <summary>One half of a length.</summary>
    private const double Half = 0.5;

    /// <summary>A quarter of a turn, because the first slice starts at the top.</summary>
    private const double Quarter = Math.PI * Half;

    /// <summary>End of each slice as a share of a turn.</summary>
    private readonly double[] _ends;

    /// <summary>Initializes a new instance of the <see cref="PieShape"/> class.</summary>
    /// <param name="layout">Available space.</param>
    internal PieShape(ChartLayout layout)
    {
        Points = layout.Model.Series is [var series, ..] ? series.Points : [];
        _ends = new double[Points.Length];
        foreach (var point in Points)
        {
            Total += Size(point);
        }

        var sum = 0D;
        for (var index = 0; index < _ends.Length; index++)
        {
            sum += Size(Points[index]);
            _ends[index] = Total > 0 ? sum / Total : 0;
        }

        var area = layout.Plot;
        var rows = Points.Length * Row;
        if (area.Width < NarrowWidth)
        {
            var free = Math.Max(area.Height - rows - Space, area.Height * WidthShare);
            Outer = Math.Clamp(Math.Min(free, area.Width) * Half, 1, LargestRadius);
            Center = new(area.Center.X, area.Y + Outer);
            List = new(area.X, area.Y + (Outer / Half) + (Space * Half), area.Width, Math.Max(0, area.Bottom - area.Y - (Outer / Half) - (Space * Half)));
            return;
        }

        Outer = Math.Clamp(Math.Min(area.Height, area.Width * WidthShare) * Half, 1, LargestRadius);
        var width = Math.Min(ListWidth, area.Width - (Outer / Half) - Space);
        var left = area.X + Math.Max(0, (area.Width - (Outer / Half) - Space - width) * Half);
        Center = new(left + Outer, area.Center.Y);
        List = new(left + (Outer / Half) + Space, Math.Max(area.Y, area.Center.Y - (rows * Half)), width, Math.Min(area.Height, rows));
    }

    /// <summary>Gets the parts.</summary>
    internal ChartPoint[] Points { get; }

    /// <summary>Gets the sum of the parts.</summary>
    internal double Total { get; }

    /// <summary>Gets the center.</summary>
    internal Point Center { get; }

    /// <summary>Gets the outer radius.</summary>
    internal double Outer { get; }

    /// <summary>Gets the radius of the hole.</summary>
    internal double Inner => Outer * Hole;

    /// <summary>Gets the area of the list.</summary>
    internal Rect List { get; }

    /// <summary>Returns the share of a part.</summary>
    /// <param name="index">Position.</param>
    /// <returns>A number between zero and one.</returns>
    internal double Share(int index) => _ends[index] - Start(index);

    /// <summary>Creates the outline of a slice.</summary>
    /// <param name="index">Position.</param>
    /// <returns>Corners that follow the two circles.</returns>
    internal List<Point> Outline(int index)
    {
        const double step = 0.006;
        var (from, to) = (Start(index), _ends[index]);
        var points = new List<Point>();
        for (var share = from; share < to; share += step)
        {
            points.Add(At(share, Outer));
        }

        points.Add(At(to, Outer));
        for (var share = to; share > from; share -= step)
        {
            points.Add(At(share, Inner));
        }

        points.Add(At(from, Inner));
        return points;
    }

    /// <summary>Returns the line at the start of a slice.</summary>
    /// <param name="index">Position.</param>
    /// <returns>Both ends.</returns>
    internal (Point From, Point To) Border(int index) => (At(Start(index), Inner), At(Start(index), Outer));

    /// <summary>Finds a slice or its row in the list.</summary>
    /// <param name="point">Position.</param>
    /// <returns>The position of the part, or -1.</returns>
    internal int Find(Point point)
    {
        if (List.Contains(point))
        {
            var row = (int)((point.Y - List.Y) / Row);
            return row < Points.Length ? row : -1;
        }

        var offset = point - Center;
        var distance = Math.Sqrt((offset.X * offset.X) + (offset.Y * offset.Y));
        if (distance > Outer || distance < Inner)
        {
            return -1;
        }

        var turn = (Math.Atan2(offset.Y, offset.X) + Quarter) / Math.Tau;
        return Array.FindIndex(_ends, end => end >= (turn < 0 ? turn + 1 : turn));
    }

    /// <summary>Returns the size of a part.</summary>
    /// <param name="point">Part.</param>
    /// <returns>Its value. Values below zero have no share of a whole.</returns>
    private static double Size(in ChartPoint point) => point.Y > 0 ? point.Y : 0;

    /// <summary>Returns the start of a slice.</summary>
    /// <param name="index">Position.</param>
    /// <returns>A share of a turn.</returns>
    private double Start(int index) => index == 0 ? 0 : _ends[index - 1];

    /// <summary>Returns a place on a circle.</summary>
    /// <param name="share">Share of a turn.</param>
    /// <param name="radius">Radius.</param>
    /// <returns>The place.</returns>
    private Point At(double share, double radius)
    {
        var (sine, cosine) = Math.SinCos((share * Math.Tau) - Quarter);
        return new(Center.X + (cosine * radius), Center.Y + (sine * radius));
    }
}
