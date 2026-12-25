// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Media;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Writes a chart as scalable vector graphics.</summary>
internal sealed class SvgCanvas : IChartCanvas
{
    /// <summary>Distance between the top of a text and its base line, as a share of the text size.</summary>
    private const double Baseline = 0.95;

    /// <summary>Weight of emphasized text.</summary>
    private const string Strong = "600";

    /// <summary>Weight of other text.</summary>
    private const string Normal = "400";

    /// <summary>Largest value of a color part.</summary>
    private const double Opaque = 255;

    /// <summary>Elements of the document.</summary>
    private readonly StringBuilder _body = new();

    /// <summary>Number of visible areas.</summary>
    private int _clips;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Line(Point from, Point to, Color color, double width) =>
        Append($"""<line x1="{from.X:0.##}" y1="{from.Y:0.##}" x2="{to.X:0.##}" y2="{to.Y:0.##}" stroke="{Name(color)}" stroke-opacity="{Opacity(color):0.###}" stroke-width="{width:0.##}"/>""");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Polyline(IReadOnlyList<Point> points, Color color, double width) =>
        Append($"""<polyline points="{Points(points)}" fill="none" stroke="{Name(color)}" stroke-width="{width:0.##}" stroke-linejoin="round" stroke-linecap="round"/>""");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Polygon(IReadOnlyList<Point> points, Color color) =>
        Append($"""<polygon points="{Points(points)}" fill="{Name(color)}" fill-opacity="{Opacity(color):0.###}"/>""");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Rectangle(Rect area, Color color, double radius = 0)
    {
        var fill = $"fill=\"{Name(color)}\" fill-opacity=\"{Opacity(color).ToString("0.###", CultureInfo.InvariantCulture)}\"";
        Append($"""<rect x="{area.X:0.##}" y="{area.Y:0.##}" width="{area.Width:0.##}" height="{area.Height:0.##}" rx="{radius:0.##}" {fill}/>""");
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Circle(Point center, double radius, Color color) =>
        Append($"""<circle cx="{center.X:0.##}" cy="{center.Y:0.##}" r="{radius:0.##}" fill="{Name(color)}" fill-opacity="{Opacity(color):0.###}"/>""");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Text(string text, Point position, Color color, double size, bool isStrong = false)
    {
        var place = string.Create(CultureInfo.InvariantCulture, $"""x="{position.X:0.##}" y="{position.Y + (size * Baseline):0.##}" """);
        Append($"""<text {place}font-size="{size:0.##}" font-weight="{(isStrong ? Strong : Normal)}" fill="{Name(color)}">{WebUtility.HtmlEncode(text)}</text>""");
    }

    /// <inheritdoc/>
    public IDisposable Clip(Rect area)
    {
        _clips++;
        Append($"""<clipPath id="c{_clips}"><rect x="{area.X:0.##}" y="{area.Y:0.##}" width="{area.Width:0.##}" height="{area.Height:0.##}"/></clipPath>""");
        Append($"""<g clip-path="url(#c{_clips})">""");
        return new Area(_body);
    }

    /// <summary>Creates the complete document.</summary>
    /// <param name="size">Size of the chart.</param>
    /// <param name="title">Description for people who cannot see the picture.</param>
    /// <returns>XML text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Finish(Size size, string title)
    {
        const string font = "Inter, 'Segoe UI', Arial, sans-serif";
        var area = string.Create(CultureInfo.InvariantCulture, $"""width="{size.Width:0.##}" height="{size.Height:0.##}" viewBox="0 0 {size.Width:0.##} {size.Height:0.##}" """);
        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <svg xmlns="http://www.w3.org/2000/svg" {area}font-family="{font}" role="img">
            <title>{WebUtility.HtmlEncode(title)}</title>
            {_body}</svg>
            """;
    }

    /// <summary>Writes a color.</summary>
    /// <param name="color">Color.</param>
    /// <returns>Hexadecimal text without transparency.</returns>
    private static string Name(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>Returns the opacity of a color.</summary>
    /// <param name="color">Color.</param>
    /// <returns>A share between zero and one.</returns>
    private static double Opacity(Color color) => color.A / Opaque;

    /// <summary>Writes the corners of a shape.</summary>
    /// <param name="points">Corners.</param>
    /// <returns>Pairs of numbers.</returns>
    private static string Points(IReadOnlyList<Point> points)
    {
        var text = new StringBuilder();
        foreach (var point in points)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{point.X:0.##},{point.Y:0.##} ");
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>Adds an element with invariant numbers.</summary>
    /// <param name="element">Element.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Append(FormattableString element) => _body.AppendLine(element.ToString(CultureInfo.InvariantCulture));

    /// <summary>Ends a visible area.</summary>
    /// <param name="body">Elements of the document.</param>
    private sealed class Area(StringBuilder body) : IDisposable
    {
        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => body.AppendLine("</g>");
    }
}
