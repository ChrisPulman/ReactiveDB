// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws the shapes of a chart, on the screen or into a file.</summary>
internal interface IChartCanvas
{
    /// <summary>Draws a straight line.</summary>
    /// <param name="from">First end.</param>
    /// <param name="to">Second end.</param>
    /// <param name="color">Color of the line.</param>
    /// <param name="width">Thickness.</param>
    void Line(Point from, Point to, Color color, double width);

    /// <summary>Draws connected lines.</summary>
    /// <param name="points">Corners.</param>
    /// <param name="color">Color of the lines.</param>
    /// <param name="width">Thickness.</param>
    void Polyline(IReadOnlyList<Point> points, Color color, double width);

    /// <summary>Fills an area.</summary>
    /// <param name="points">Corners.</param>
    /// <param name="color">Color, which can be transparent.</param>
    void Polygon(IReadOnlyList<Point> points, Color color);

    /// <summary>Fills a rectangle.</summary>
    /// <param name="area">Rectangle.</param>
    /// <param name="color">Color, which can be transparent.</param>
    /// <param name="radius">Radius of the corners.</param>
    void Rectangle(Rect area, Color color, double radius = 0);

    /// <summary>Fills a circle.</summary>
    /// <param name="center">Center.</param>
    /// <param name="radius">Radius.</param>
    /// <param name="color">Color, which can be transparent.</param>
    void Circle(Point center, double radius, Color color);

    /// <summary>Writes one line of text.</summary>
    /// <param name="text">Text.</param>
    /// <param name="position">Upper left corner.</param>
    /// <param name="color">Text color.</param>
    /// <param name="size">Text size.</param>
    /// <param name="isStrong">Whether the text is emphasized.</param>
    void Text(string text, Point position, Color color, double size, bool isStrong = false);

    /// <summary>Limits the following shapes to an area.</summary>
    /// <param name="area">Visible area.</param>
    /// <returns>Ends the limit when it is disposed.</returns>
    IDisposable Clip(Rect area);
}
