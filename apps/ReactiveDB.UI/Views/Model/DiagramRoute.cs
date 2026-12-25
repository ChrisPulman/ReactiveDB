// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;

namespace ReactiveDB.UI.Views.Model;

/// <summary>The course of a line with its end marks: a crow's foot for many rows, a bar for one row and a circle for none.</summary>
/// <param name="Path">Points from the referring to the referenced table.</param>
/// <param name="Marks">Strokes of the end marks.</param>
/// <param name="Circle">Center of the mark for an optional reference, or null.</param>
internal readonly record struct DiagramRoute(Point[] Path, (Point Start, Point End)[] Marks, Point? Circle)
{
    /// <summary>Radius of the mark for an optional reference.</summary>
    internal const double Radius = 4;

    /// <summary>Shortest part of a line beside a box, which holds the end marks.</summary>
    private const double Stub = 22;

    /// <summary>Distance between parallel lines.</summary>
    private const double LaneWidth = 6;

    /// <summary>Lanes beside a column. Lines to the same table share one.</summary>
    private const int Lanes = 8;

    /// <summary>Length of the crow's foot.</summary>
    private const double FootLength = 12;

    /// <summary>Half of the width of an end mark.</summary>
    private const double Spread = 5;

    /// <summary>Distance between a box and the bar for one row.</summary>
    private const double BarDistance = 7;

    /// <summary>Distance between a box and the second bar or the circle.</summary>
    private const double SecondDistance = 13;

    /// <summary>Calculates the course of a line.</summary>
    /// <param name="line">Line.</param>
    /// <param name="fromY">Height at the referring table.</param>
    /// <param name="toY">Height at the referenced table.</param>
    /// <returns>The course.</returns>
    internal static DiagramRoute Create(DiagramLine line, double fromY, double toY)
    {
        var (from, to) = (line.From.Bounds, line.To.Bounds);
        var lane = Stub + (line.To.Table % Lanes * LaneWidth);
        double start;
        double end;
        double turn;
        if (to.Right + Stub + Stub <= from.Left)
        {
            (start, end) = (from.Left, to.Right);
            turn = Math.Min(to.Right + lane, from.Left - Stub);
        }
        else if (from.Right + Stub + Stub <= to.Left)
        {
            (start, end) = (from.Right, to.Left);
            turn = Math.Max(to.Left - lane, from.Right + Stub);
        }
        else
        {
            (start, end) = (from.Right, to.Right);
            turn = Math.Max(from.Right, to.Right) + lane;
        }

        var first = Math.Sign(turn - start);
        var last = Math.Sign(turn - end);
        var optional = line.IsOptional ? new Point(end + (last * (SecondDistance + 1)), toY) : (Point?)null;
        return new([new(start, fromY), new(turn, fromY), new(turn, toY), new(end, toY)], Strokes(line, start, first, fromY, end, last, toY), optional);
    }

    /// <summary>Creates the end marks.</summary>
    /// <param name="line">Line.</param>
    /// <param name="start">Edge of the referring table.</param>
    /// <param name="first">Direction away from the referring table.</param>
    /// <param name="fromY">Height at the referring table.</param>
    /// <param name="end">Edge of the referenced table.</param>
    /// <param name="last">Direction away from the referenced table.</param>
    /// <param name="toY">Height at the referenced table.</param>
    /// <returns>Strokes.</returns>
    private static (Point Start, Point End)[] Strokes(DiagramLine line, double start, int first, double fromY, double end, int last, double toY)
    {
        var strokes = new List<(Point Start, Point End)>();
        if (line.IsUnique)
        {
            strokes.Add(Bar(start + (first * BarDistance), fromY));
        }
        else
        {
            var tip = new Point(start + (first * FootLength), fromY);
            strokes.Add((tip, new(start, fromY - Spread)));
            strokes.Add((tip, new(start, fromY + Spread)));
        }

        strokes.Add(Bar(end + (last * BarDistance), toY));
        if (!line.IsOptional)
        {
            strokes.Add(Bar(end + (last * SecondDistance), toY));
        }

        return [.. strokes];
    }

    /// <summary>Creates a bar across a line.</summary>
    /// <param name="x">Position on the line.</param>
    /// <param name="y">Height of the line.</param>
    /// <returns>The stroke.</returns>
    private static (Point Start, Point End) Bar(double x, double y) => (new(x, y - Spread), new(x, y + Spread));
}
