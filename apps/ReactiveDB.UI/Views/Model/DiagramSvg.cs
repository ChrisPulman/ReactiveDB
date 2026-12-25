// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using Avalonia.Media;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views.Model;

/// <summary>Writes a diagram as a scalable image that browsers and drawing programs open.</summary>
internal static class DiagramSvg
{
    /// <summary>Space around the diagram.</summary>
    private const double Margin = 24;

    /// <summary>Distance from the center of a line of text to its baseline, relative to the text size.</summary>
    private const double Baseline = 0.36;

    /// <summary>Part of a column that its type can always use.</summary>
    private const double TypeShare = 0.4;

    /// <summary>Space between the name and the type of a column.</summary>
    private const double TypeGap = 6;

    /// <summary>Mark for shortened text.</summary>
    private const string Ellipsis = "…";

    /// <summary>Gets a style sheet for a web page that defines its colors as variables.</summary>
    internal static string PageStyle => Style("var(--text)", "var(--muted)", "var(--back)", "var(--surface)", "var(--head)", "var(--muted)");

    /// <summary>Reads the colors on the interface thread.</summary>
    /// <param name="colors">Colors.</param>
    /// <returns>A style sheet.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Style(DiagramColors colors) =>
        Style(Hex(colors.Text), Hex(colors.Muted), Hex(colors.Background), Hex(colors.Surface), Hex(colors.Header), Hex(colors.Outline));

    /// <summary>Creates a style sheet.</summary>
    /// <param name="text">Color of text.</param>
    /// <param name="muted">Color of types and marks.</param>
    /// <param name="back">Color behind the diagram.</param>
    /// <param name="surface">Color of tables.</param>
    /// <param name="head">Color behind table names.</param>
    /// <param name="line">Color of borders and lines.</param>
    /// <returns>The style sheet.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Style(string text, string muted, string back, string surface, string head, string line) => string.Create(
        CultureInfo.InvariantCulture,
        $$"""
        text { font-family: Inter, "Segoe UI", Helvetica, Arial, sans-serif; font-size: {{DiagramFonts.TextSize}}px; fill: {{text}}; }
        .back { fill: {{back}}; }
        .box { fill: {{surface}}; }
        .head { fill: {{head}}; }
        .edge { fill: none; stroke: {{line}}; }
        .none { fill: {{back}}; stroke: {{line}}; }
        .name { font-size: {{DiagramFonts.TitleSize}}px; font-weight: 600; }
        .type { fill: {{muted}}; text-anchor: end; }
        .mark { fill: {{muted}}; font-size: 9px; }
        .more { fill: {{muted}}; }
        """);

    /// <summary>Writes the image. It is large for many tables, so callers use a worker thread.</summary>
    /// <param name="scene">Tables and lines.</param>
    /// <param name="fonts">Fonts to measure with.</param>
    /// <param name="style">Style sheet.</param>
    /// <param name="title">Title of the image.</param>
    /// <returns>The image.</returns>
    internal static string Write(DiagramScene scene, DiagramFonts fonts, string style, string title)
    {
        var area = scene.Bounds.Inflate(Margin);
        foreach (var line in scene.Lines)
        {
            foreach (var point in line.Route().Path)
            {
                area = area.Union(new Avalonia.Rect(point, point).Inflate(Margin));
            }
        }

        var svg = new StringBuilder();
        Append(svg, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{area.Width:0.#}\" height=\"{area.Height:0.#}\" viewBox=\"{area.X:0.#} {area.Y:0.#} {area.Width:0.#} {area.Height:0.#}\">");
        Append(svg, $"<title>{Escape(title)}</title>");
        _ = svg.Append("<style>").Append(style).Append("</style>\n");
        Append(svg, $"<rect class=\"back\" x=\"{area.X:0.#}\" y=\"{area.Y:0.#}\" width=\"{area.Width:0.#}\" height=\"{area.Height:0.#}\"/>");
        foreach (var line in scene.Lines)
        {
            AppendLine(svg, line);
        }

        foreach (var box in scene.Boxes)
        {
            AppendBox(svg, box, fonts);
        }

        return svg.Append("</svg>\n").ToString();
    }

    /// <summary>Appends a line of markup.</summary>
    /// <param name="svg">Destination.</param>
    /// <param name="markup">Markup with numbers in the format of the standard.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void Append(StringBuilder svg, FormattableString markup) => svg.Append(markup.ToString(CultureInfo.InvariantCulture)).Append('\n');

    /// <summary>Writes a color.</summary>
    /// <param name="brush">Brush.</param>
    /// <returns>The color without transparency.</returns>
    private static string Hex(IBrush? brush) => brush is ISolidColorBrush { Color: var color } ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : "none";

    /// <summary>Protects text in markup.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Markup.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Escape(string text) => System.Net.WebUtility.HtmlEncode(text);

    /// <summary>Shortens text that does not fit.</summary>
    /// <param name="font">Font.</param>
    /// <param name="text">Text.</param>
    /// <param name="width">Available width.</param>
    /// <returns>Markup.</returns>
    private static string Fit(GridFont font, string text, double width)
    {
        if (font.Estimate(text) <= width)
        {
            return Escape(text);
        }

        var length = text.Length - 1;
        while (length > 0 && font.Estimate(text[..length]) + DiagramFonts.TextSize > width)
        {
            length--;
        }

        return Escape(text[..length] + Ellipsis);
    }

    /// <summary>Appends a line with its end marks.</summary>
    /// <param name="svg">Destination.</param>
    /// <param name="line">Line.</param>
    private static void AppendLine(StringBuilder svg, DiagramLine line)
    {
        var route = line.Route();
        var path = new StringBuilder();
        foreach (var point in route.Path)
        {
            _ = path.Append(path.Length == 0 ? 'M' : 'L').Append(CultureInfo.InvariantCulture, $"{point.X:0.#} {point.Y:0.#}");
        }

        foreach (var (start, end) in route.Marks)
        {
            _ = path.Append(CultureInfo.InvariantCulture, $"M{start.X:0.#} {start.Y:0.#}L{end.X:0.#} {end.Y:0.#}");
        }

        Append(svg, $"<path class=\"edge\" d=\"{path}\"/>");
        if (route.Circle is { } center)
        {
            Append(svg, $"<circle class=\"none\" cx=\"{center.X:0.#}\" cy=\"{center.Y:0.#}\" r=\"{DiagramRoute.Radius}\"/>");
        }
    }

    /// <summary>Appends a table.</summary>
    /// <param name="svg">Destination.</param>
    /// <param name="box">Table.</param>
    /// <param name="fonts">Fonts.</param>
    private static void AppendBox(StringBuilder svg, DiagramBox box, DiagramFonts fonts)
    {
        var (x, y, width, height) = (box.Position.X, box.Position.Y, box.Bounds.Width, box.Bounds.Height);
        Append(svg, $"<g><title>{Escape(box.Title)}</title><rect class=\"box\" x=\"{x}\" y=\"{y}\" width=\"{width}\" height=\"{height}\" rx=\"{DiagramPainter.Corner}\"/>");
        var title = box.RowBounds(DiagramBox.TitleRow);
        var (corner, right, bottom) = (DiagramPainter.Corner, title.Right, title.Bottom);
        var head = string.Create(CultureInfo.InvariantCulture, $"M{x} {bottom}V{y + corner}Q{x} {y} {x + corner} {y}H{right - corner}Q{right} {y} {right} {y + corner}V{bottom}Z");
        Append(svg, $"<path class=\"head\" d=\"{head}\"/>");
        var name = Fit(fonts.Title, box.Title, width - DiagramBox.Padding - DiagramBox.Padding);
        Append(svg, $"<text class=\"name\" x=\"{x + DiagramBox.Padding}\" y=\"{title.Center.Y + (DiagramFonts.TitleSize * Baseline):0.#}\">{name}</text>");
        for (var row = 0; row < box.Columns.Count; row++)
        {
            AppendColumn(svg, box, row, fonts);
        }

        if (box.More is { } more)
        {
            Append(svg, $"<text class=\"more\" x=\"{x + DiagramBox.MarkWidth + TypeGap}\" y=\"{Center(box, box.Columns.Count):0.#}\">{Escape(more)}</text>");
        }

        Append(svg, $"<rect class=\"edge\" x=\"{x}\" y=\"{y}\" width=\"{width}\" height=\"{height}\" rx=\"{DiagramPainter.Corner}\"/></g>");
    }

    /// <summary>Appends a column.</summary>
    /// <param name="svg">Destination.</param>
    /// <param name="box">Table.</param>
    /// <param name="row">Row.</param>
    /// <param name="fonts">Fonts.</param>
    private static void AppendColumn(StringBuilder svg, DiagramBox box, int row, DiagramFonts fonts)
    {
        var column = box.Columns[row];
        var place = box.RowBounds(row);
        var y = Center(box, row);
        var mark = column.Traits switch
        {
            var traits when (traits & ColumnTraits.PrimaryKey) != 0 => "PK",
            var traits when (traits & ColumnTraits.ForeignKey) != 0 => "FK",
            _ => null,
        };
        if (mark is not null)
        {
            Append(svg, $"<text class=\"mark\" x=\"{place.X + TypeGap}\" y=\"{y:0.#}\">{mark}</text>");
        }

        var left = place.X + DiagramBox.MarkWidth + TypeGap;
        var free = place.Right - DiagramBox.Padding - left;
        var type = column.Detail ?? string.Empty;
        var rest = Math.Max(free * TypeShare, free - fonts.Text.Estimate(column.Name) - DiagramBox.Padding);
        Append(svg, $"<text class=\"type\" x=\"{place.Right - DiagramBox.Padding}\" y=\"{y:0.#}\">{Fit(fonts.Text, type, rest)}</text>");
        var used = Math.Min(rest, fonts.Text.Estimate(type));
        Append(svg, $"<text x=\"{left}\" y=\"{y:0.#}\">{Fit(fonts.Text, column.Name, free - used - TypeGap)}</text>");
    }

    /// <summary>Gets the baseline of a row.</summary>
    /// <param name="box">Table.</param>
    /// <param name="row">Row.</param>
    /// <returns>The height.</returns>
    private static double Center(DiagramBox box, int row) => box.RowBounds(row).Center.Y + (DiagramFonts.TextSize * Baseline);
}
