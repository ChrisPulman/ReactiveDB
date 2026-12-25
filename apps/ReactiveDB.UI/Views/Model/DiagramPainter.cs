// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views.Model;

/// <summary>Draws the visible part of a diagram.</summary>
/// <param name="fonts">Fonts.</param>
internal sealed class DiagramPainter(DiagramFonts fonts) : IDisposable
{
    /// <summary>Scale below which columns cannot be read and only table names are drawn.</summary>
    internal const double DetailZoom = 0.42;

    /// <summary>Radius of the corners.</summary>
    internal const double Corner = 4;

    /// <summary>Size of key marks.</summary>
    internal const double MarkSize = 12;

    /// <summary>Grid on which the icons were designed.</summary>
    internal const double IconGrid = 24;

    /// <summary>Center position.</summary>
    private const double Half = 0.5;

    /// <summary>Smallest text on the screen that is drawn.</summary>
    private const double SmallestText = 5;

    /// <summary>Size on the screen of names in a small diagram.</summary>
    private const double NameSize = 12;

    /// <summary>Part of a small box that its name can fill.</summary>
    private const double NameShare = 0.7;

    /// <summary>Part of a column that its type can always use.</summary>
    private const double TypeShare = 0.4;

    /// <summary>Column under which names are kept.</summary>
    private const int NameColumn = 0;

    /// <summary>Column under which types are kept.</summary>
    private const int TypeColumn = 1;

    /// <summary>Factor that keeps the columns of all tables apart.</summary>
    private const int RowFactor = 1000;

    /// <summary>Width that every measured name fits into.</summary>
    private const double AnyWidth = 10_000;

    /// <summary>Column under which complete table names are kept.</summary>
    private const int CompleteColumn = 2;

    /// <summary>Laid out table names.</summary>
    private readonly GridLines _titles = new(fonts.Title);

    /// <summary>Laid out columns.</summary>
    private readonly GridLines _texts = new(fonts.Text);

    /// <inheritdoc/>
    public void Dispose()
    {
        _titles.Dispose();
        _texts.Dispose();
    }

    /// <summary>Forgets the text of every table, after which positions can stand for other tables.</summary>
    internal void Clear()
    {
        _titles.Clear();
        _texts.Clear();
    }

    /// <summary>Draws one frame. The context is already scaled and moved to the coordinates of the diagram.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="scene">Tables and lines.</param>
    /// <param name="colors">Colors.</param>
    /// <param name="highlight">Emphasis.</param>
    /// <param name="area">Visible area.</param>
    /// <param name="zoom">Scale.</param>
    internal void Draw(DrawingContext context, DiagramScene scene, DiagramColors colors, DiagramHighlight highlight, in Rect area, double zoom)
    {
        var strokes = DiagramStrokes.Create(colors, zoom);
        DrawLines(context, scene, strokes, highlight, area);
        var related = highlight.Selected is { } center ? scene.Graph.Neighbors(center.Table) : null;
        foreach (var box in scene.Boxes)
        {
            if (ReferenceEquals(box, highlight.Selected) || !box.Bounds.Intersects(area))
            {
                continue;
            }

            var outline = related?.Contains(box.Table) is true ? strokes.Strong : strokes.Plain;
            DrawBox(context, box, colors, highlight.Found.Contains(box.Table) ? strokes.Found : outline, highlight, zoom);
        }

        if (highlight.Selected is { } selected)
        {
            DrawBox(context, selected, colors, strokes.Strong, highlight, zoom);
        }

        _titles.Trim();
        _texts.Trim();
    }

    /// <summary>Draws the lines, those of the selected table above the others.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="scene">Tables and lines.</param>
    /// <param name="strokes">Pens.</param>
    /// <param name="highlight">Emphasis.</param>
    /// <param name="area">Visible area.</param>
    private static void DrawLines(DrawingContext context, DiagramScene scene, DiagramStrokes strokes, DiagramHighlight highlight, in Rect area)
    {
        foreach (var line in scene.Lines)
        {
            if (!highlight.Contains(line) && line.Area.Intersects(area))
            {
                DrawLine(context, line, strokes.Plain, strokes);
            }
        }

        foreach (var line in scene.Lines)
        {
            if (highlight.Contains(line))
            {
                DrawLine(context, line, strokes.Strong, strokes);
            }
        }
    }

    /// <summary>Draws a line with its end marks.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="line">Line.</param>
    /// <param name="pen">Stroke.</param>
    /// <param name="strokes">Scale and background.</param>
    private static void DrawLine(DrawingContext context, DiagramLine line, Pen pen, DiagramStrokes strokes)
    {
        var route = line.Route();
        for (var index = 1; index < route.Path.Length; index++)
        {
            context.DrawLine(pen, route.Path[index - 1], route.Path[index]);
        }

        if (strokes.Zoom < DetailZoom)
        {
            return;
        }

        foreach (var (start, end) in route.Marks)
        {
            context.DrawLine(pen, start, end);
        }

        if (route.Circle is { } center)
        {
            context.DrawEllipse(strokes.Background, pen, center, DiagramRoute.Radius, DiagramRoute.Radius);
        }
    }

    /// <summary>Draws an icon.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="icon">Shape on the icon grid.</param>
    /// <param name="brush">Color.</param>
    /// <param name="origin">Top left corner.</param>
    private static void DrawIcon(DrawingContext context, Geometry icon, IBrush? brush, Point origin)
    {
        const double scale = MarkSize / IconGrid;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(origin.X, origin.Y)))
        {
            context.DrawGeometry(brush, null, icon);
        }
    }

    /// <summary>Returns text as it is.</summary>
    /// <param name="column">Column, which does not matter.</param>
    /// <param name="value">Text.</param>
    /// <returns>The text.</returns>
    private static string Same(int column, object? value) => (string)value!;

    /// <summary>Draws a table.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="box">Table.</param>
    /// <param name="colors">Colors.</param>
    /// <param name="outline">Outline.</param>
    /// <param name="highlight">Emphasis.</param>
    /// <param name="zoom">Scale.</param>
    private void DrawBox(DrawingContext context, DiagramBox box, DiagramColors colors, Pen outline, DiagramHighlight highlight, double zoom)
    {
        var bounds = box.Bounds;
        var title = ReferenceEquals(box, highlight.Selected) ? colors.Selection : colors.Header;
        if (zoom < DetailZoom)
        {
            context.DrawRectangle(title, outline, bounds, Corner, Corner);
            DrawName(context, box, colors, zoom);
            return;
        }

        context.DrawRectangle(colors.Surface, null, bounds, Corner, Corner);
        context.DrawRectangle(title, null, new RoundedRect(box.RowBounds(DiagramBox.TitleRow), Corner, Corner, box.Columns.Count == 0 ? Corner : 0, box.Columns.Count == 0 ? Corner : 0));
        if (highlight.Row is { } target && ReferenceEquals(target.Box, box))
        {
            context.FillRectangle(colors.Selection ?? Brushes.Transparent, box.RowBounds(target.Row));
        }

        var line = _titles.Get(box.Table, NameColumn, box.Title, bounds.Width - DiagramBox.Padding - DiagramBox.Padding, Same);
        line.Draw(context, colors.Text, new(bounds.X + DiagramBox.Padding, bounds.Y + ((DiagramBox.TitleHeight - line.Size.Height) * Half)));
        for (var row = 0; row < box.Columns.Count; row++)
        {
            DrawColumn(context, box, row, colors);
        }

        if (box.More is { } more)
        {
            var place = box.RowBounds(box.Columns.Count);
            var text = _texts.Get(box.Table, -1, more, place.Width - DiagramBox.MarkWidth - DiagramBox.Padding, Same);
            text.Draw(context, colors.Muted, new(place.X + DiagramBox.MarkWidth + (DiagramBox.Padding * Half), place.Y + ((place.Height - text.Size.Height) * Half)));
        }

        context.DrawRectangle(null, outline, bounds, Corner, Corner);
    }

    /// <summary>Draws the mark, name and type of a column.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="box">Table.</param>
    /// <param name="row">Row.</param>
    /// <param name="colors">Colors.</param>
    private void DrawColumn(DrawingContext context, DiagramBox box, int row, DiagramColors colors)
    {
        var column = box.Columns[row];
        var place = box.RowBounds(row);
        var icon = column.Traits switch
        {
            var traits when (traits & ColumnTraits.PrimaryKey) != 0 => Icons.Key,
            var traits when (traits & ColumnTraits.ForeignKey) != 0 => Icons.ForeignKey,
            _ => null,
        };
        if (icon is not null)
        {
            DrawIcon(context, icon, colors.Muted, new(place.X + (DiagramBox.Padding * Half), place.Y + ((place.Height - MarkSize) * Half)));
        }

        var left = place.X + DiagramBox.MarkWidth + (DiagramBox.Padding * Half);
        var free = place.Right - DiagramBox.Padding - left;
        var rest = Math.Max(free * TypeShare, free - fonts.Text.Estimate(column.Name) - DiagramBox.Padding);
        var type = _texts.Get(box.Table, (row * RowFactor) + TypeColumn, column.Detail ?? string.Empty, rest, Same);
        type.Draw(context, colors.Muted, new(place.Right - DiagramBox.Padding - type.Size.Width, place.Y + ((place.Height - type.Size.Height) * Half)));
        var name = _texts.Get(box.Table, (row * RowFactor) + NameColumn, column.Name, free - type.Size.Width - (DiagramBox.Padding * Half), Same);
        name.Draw(context, colors.Text, new(left, place.Y + ((place.Height - name.Size.Height) * Half)));
    }

    /// <summary>Draws the name of a small table as large as it can be read.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="box">Table.</param>
    /// <param name="colors">Colors.</param>
    /// <param name="zoom">Scale.</param>
    private void DrawName(DrawingContext context, DiagramBox box, DiagramColors colors, double zoom)
    {
        var name = _titles.Get(box.Table, CompleteColumn, box.Title, AnyWidth, Same);
        var bounds = box.Bounds;
        var scale = Math.Min((bounds.Width - DiagramBox.Padding) / name.Size.Width, bounds.Height * NameShare / name.Size.Height);
        scale = Math.Min(scale, NameSize / (DiagramFonts.TitleSize * zoom));
        if (scale * zoom * DiagramFonts.TitleSize < SmallestText)
        {
            return;
        }

        var origin = new Point(bounds.Center.X - (name.Size.Width * scale * Half), bounds.Center.Y - (name.Size.Height * scale * Half));
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(origin.X, origin.Y)))
        {
            name.Draw(context, colors.Text, default);
        }
    }
}
