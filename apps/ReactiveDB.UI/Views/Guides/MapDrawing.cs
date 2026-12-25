// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;
using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Shapes of a map prepared for one size. Moving the map only moves the prepared shapes.</summary>
internal sealed class MapDrawing
{
    /// <summary>Radius of a point in pixels.</summary>
    internal const double PointRadius = 4;

    /// <summary>Radius of a point among many.</summary>
    private const double SmallRadius = 2;

    /// <summary>Number of shapes above which points are small, so that dense and empty regions differ.</summary>
    private const int ManyShapes = 2_000;

    /// <summary>Pixels within which only one point is drawn, because others would hide it.</summary>
    private const double PointCell = 3;

    /// <summary>Pixels between two drawn points of a line. Smaller steps cannot be seen.</summary>
    private const double SmallestStep = 0.7;

    /// <summary>Width of lines.</summary>
    private const double LineWidth = 2;

    /// <summary>Width of the edge around points, of which the point covers one half.</summary>
    private const double EdgeWidth = 2;

    /// <summary>Share of the color within areas.</summary>
    private const double AreaOpacity = 0.25;

    /// <summary>Bits that keep the two numbers of a cell apart.</summary>
    private const int CellShift = 32;

    /// <summary>Corners of a point, which looks round in its size.</summary>
    private static readonly Point[] Circle = CreateCircle(PointRadius);

    /// <summary>Corners of a point among many.</summary>
    private static readonly Point[] SmallCircle = CreateCircle(SmallRadius);

    /// <summary>View for which the shapes are prepared.</summary>
    private readonly MapCamera _camera;

    /// <summary>Filled areas.</summary>
    private readonly StreamGeometry _areas = new();

    /// <summary>Lines without the borders of areas.</summary>
    private readonly StreamGeometry _lines = new();

    /// <summary>Points as small filled circles.</summary>
    private readonly StreamGeometry _points = new();

    /// <summary>Initializes a new instance of the <see cref="MapDrawing"/> class.</summary>
    /// <param name="camera">View for which the shapes are prepared.</param>
    private MapDrawing(in MapCamera camera) => _camera = camera;

    /// <summary>Prepares the shapes within and around a view.</summary>
    /// <param name="shapes">Shapes.</param>
    /// <param name="camera">View.</param>
    /// <returns>The drawing.</returns>
    internal static MapDrawing Create(IReadOnlyList<MapShape> shapes, in MapCamera camera)
    {
        var drawing = new MapDrawing(camera);
        var visible = Around(camera);
        using var areas = drawing._areas.Open();
        using var lines = drawing._lines.Open();
        using var points = drawing._points.Open();
        areas.SetFillRule(FillRule.NonZero);
        points.SetFillRule(FillRule.NonZero);
        var used = new HashSet<long>();
        var circle = shapes.Count > ManyShapes ? SmallCircle : Circle;
        foreach (var shape in shapes)
        {
            if (!shape.Bounds.Touches(visible))
            {
                continue;
            }

            foreach (var part in shape.Parts)
            {
                var corners = shape.Points.AsSpan(part.Start, part.Count);
                if (part.Kind is ShapeKind.Point)
                {
                    AddPoints(points, corners, camera, circle, used);
                    continue;
                }

                AddLine(part.Kind is ShapeKind.Area ? areas : lines, corners, camera, part.Kind is ShapeKind.Area);
            }
        }

        return drawing;
    }

    /// <summary>Reports whether the prepared shapes fill a view.</summary>
    /// <param name="camera">View.</param>
    /// <returns>Whether moving them is enough.</returns>
    internal bool Covers(in MapCamera camera)
    {
        if (camera with { Middle = _camera.Middle } != _camera)
        {
            return false;
        }

        var offset = Offset(camera);
        return Math.Abs(offset.X) <= camera.Width && Math.Abs(offset.Y) <= camera.Height;
    }

    /// <summary>Draws the shapes.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="camera">Current view, which the prepared shapes cover.</param>
    /// <param name="color">Color of the shapes.</param>
    /// <param name="edge">Color around points, which separates them from areas.</param>
    internal void Draw(DrawingContext context, in MapCamera camera, IBrush color, IBrush? edge)
    {
        var pen = new Pen(color, LineWidth, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateTranslation(Offset(camera))))
        {
            using (context.PushOpacity(AreaOpacity))
            {
                context.DrawGeometry(color, null, _areas);
            }

            context.DrawGeometry(null, pen, _areas);
            context.DrawGeometry(null, pen, _lines);

            // All edges are drawn before the first point, so that they do not hide the neighbours of a point.
            context.DrawGeometry(null, new Pen(edge, EdgeWidth), _points);
            context.DrawGeometry(color, null, _points);
        }
    }

    /// <summary>Draws only the borders of the shapes, for the view for which they are prepared.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="pen">Line.</param>
    internal void Outline(DrawingContext context, IPen pen)
    {
        context.DrawGeometry(null, pen, _areas);
        context.DrawGeometry(null, pen, _lines);
        context.DrawGeometry(null, pen, _points);
    }

    /// <summary>Creates the corners of a point.</summary>
    /// <param name="radius">Radius in pixels.</param>
    /// <returns>Corners around zero.</returns>
    private static Point[] CreateCircle(double radius)
    {
        const int corners = 10;
        var points = new Point[corners];
        for (var index = 0; index < corners; index++)
        {
            var (sine, cosine) = Math.SinCos(Math.Tau * index / corners);
            points[index] = new(cosine * radius, sine * radius);
        }

        return points;
    }

    /// <summary>Extends a view by its own size to all sides.</summary>
    /// <param name="camera">View.</param>
    /// <returns>The rectangle.</returns>
    private static MapBounds Around(in MapCamera camera)
    {
        var bounds = camera.Bounds;
        var (width, height) = (bounds.Right - bounds.Left, bounds.Top - bounds.Bottom);
        return new(bounds.Left - width, bounds.Bottom - height, bounds.Right + width, bounds.Top + height);
    }

    /// <summary>Adds points that no other point hides.</summary>
    /// <param name="target">Destination.</param>
    /// <param name="points">Positions.</param>
    /// <param name="camera">View.</param>
    /// <param name="circle">Corners of a point.</param>
    /// <param name="used">Cells that already have a point.</param>
    private static void AddPoints(StreamGeometryContext target, ReadOnlySpan<MapPoint> points, in MapCamera camera, Point[] circle, HashSet<long> used)
    {
        foreach (var point in points)
        {
            var (x, y) = camera.ToScreen(point);
            var cell = ((long)Math.Floor(x / PointCell) << CellShift) | (uint)(int)Math.Floor(y / PointCell);
            if (!used.Add(cell))
            {
                continue;
            }

            var middle = new Point(x, y);
            target.BeginFigure(middle + circle[0]);
            for (var index = 1; index < circle.Length; index++)
            {
                target.LineTo(middle + circle[index]);
            }

            target.EndFigure(true);
        }
    }

    /// <summary>Adds a line or ring without steps that are too small to be seen.</summary>
    /// <param name="target">Destination.</param>
    /// <param name="points">Positions.</param>
    /// <param name="camera">View.</param>
    /// <param name="isClosed">Whether it is a filled ring.</param>
    private static void AddLine(StreamGeometryContext target, ReadOnlySpan<MapPoint> points, in MapCamera camera, bool isClosed)
    {
        var last = camera.ToScreen(points[0]);
        target.BeginFigure(new(last.X, last.Y), isClosed);
        for (var index = 1; index < points.Length; index++)
        {
            var next = camera.ToScreen(points[index]);
            if (index != points.Length - 1 && Math.Abs(next.X - last.X) + Math.Abs(next.Y - last.Y) < SmallestStep)
            {
                continue;
            }

            target.LineTo(new(next.X, next.Y));
            last = next;
        }

        target.EndFigure(isClosed);
    }

    /// <summary>Measures how far the map was moved since the shapes were prepared.</summary>
    /// <param name="camera">Current view.</param>
    /// <returns>Pixels.</returns>
    private Vector Offset(in MapCamera camera)
    {
        var (x, y) = camera.ToScreen(_camera.Middle);
        var middle = camera.ToScreen(camera.Middle);
        return new(x - middle.X, y - middle.Y);
    }
}
