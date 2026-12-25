// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws a chart on a control or an image.</summary>
/// <param name="context">Destination.</param>
internal sealed class DrawingCanvas(DrawingContext context) : IChartCanvas
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Line(Point from, Point to, Color color, double width) => context.DrawLine(new ImmutablePen(new ImmutableSolidColorBrush(color), width), from, to);

    /// <inheritdoc/>
    public void Polyline(IReadOnlyList<Point> points, Color color, double width)
    {
        var pen = new ImmutablePen(new ImmutableSolidColorBrush(color), width, null, PenLineCap.Round, PenLineJoin.Round);
        context.DrawGeometry(null, pen, Shape(points, false));
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Polygon(IReadOnlyList<Point> points, Color color) => context.DrawGeometry(new ImmutableSolidColorBrush(color), null, Shape(points, true));

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Rectangle(Rect area, Color color, double radius = 0) => context.DrawRectangle(new ImmutableSolidColorBrush(color), null, area, radius, radius);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Circle(Point center, double radius, Color color) => context.DrawEllipse(new ImmutableSolidColorBrush(color), null, center, radius, radius);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Text(string text, Point position, Color color, double size, bool isStrong = false) =>
        context.DrawText(ChartFont.Create(text, size, isStrong, new ImmutableSolidColorBrush(color)), position);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IDisposable Clip(Rect area) => context.PushClip(area);

    /// <summary>Connects points.</summary>
    /// <param name="points">Corners.</param>
    /// <param name="isClosed">Whether the shape is filled.</param>
    /// <returns>The shape.</returns>
    private static StreamGeometry Shape(IReadOnlyList<Point> points, bool isClosed)
    {
        var geometry = new StreamGeometry();
        using var shape = geometry.Open();
        if (points.Count == 0)
        {
            return geometry;
        }

        shape.BeginFigure(points[0], isClosed);
        for (var index = 1; index < points.Count; index++)
        {
            shape.LineTo(points[index]);
        }

        shape.EndFigure(isClosed);
        return geometry;
    }
}
