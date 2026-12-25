// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Views;

/// <summary>Draws the visible part of a grid.</summary>
/// <param name="grid">Grid to draw.</param>
internal sealed class GridPainter(ResultGrid grid) : IDisposable
{
    /// <summary>Space beside cell text.</summary>
    internal const double CellPadding = 8;

    /// <summary>Space on both sides of a cell.</summary>
    internal const double TotalPadding = CellPadding * 2;

    /// <summary>Space for a sort mark with its order.</summary>
    internal const double MarkWidth = 24;

    /// <summary>Space for the triangle of a sort mark.</summary>
    private const double ArrowWidth = 14;

    /// <summary>Column number under which row numbers are kept.</summary>
    private const int NumberColumn = -1;

    /// <summary>Row number under which column names are kept.</summary>
    private const int NameRow = -1;

    /// <summary>Width that every row number fits into.</summary>
    private const double NumberWidth = 1000;

    /// <summary>Text shown for a missing value.</summary>
    private const string NullText = "null";

    /// <summary>Center position.</summary>
    private const double Half = 0.5;

    /// <summary>Focus outline width.</summary>
    private const double FocusWidth = 2;

    /// <summary>Width of the bar beside a changed value or a new row.</summary>
    private const double BarWidth = 3;

    /// <summary>Height of the bar drawn for a value that is loading.</summary>
    private const double PlaceholderHeight = 8;

    /// <summary>Shortest bar relative to its cell.</summary>
    private const double PlaceholderShare = 0.35;

    /// <summary>Different lengths of the bars, so that they look like text.</summary>
    private const int PlaceholderSteps = 5;

    /// <summary>Length difference between bars, relative to the cell.</summary>
    private const double PlaceholderStep = 0.08;

    /// <summary>Mixes rows into the bar length.</summary>
    private const int RowFactor = 7;

    /// <summary>Mixes columns into the bar length.</summary>
    private const int ColumnFactor = 3;

    /// <summary>Triangle that points up.</summary>
    private static readonly Geometry Ascending = Geometry.Parse("M0,5 L4,0 L8,5 Z");

    /// <summary>Triangle that points down.</summary>
    private static readonly Geometry Descending = Geometry.Parse("M0,0 L4,5 L8,0 Z");

    /// <summary>Rows of the present frame.</summary>
    private readonly List<object?[]?> _frame = [];

    /// <summary>Laid out values and row numbers.</summary>
    private GridLines? _cells;

    /// <summary>Laid out column names.</summary>
    private GridLines? _names;

    /// <summary>Formats the values.</summary>
    private Func<int, object?, string>? _preview;

    /// <summary>Gets the font of the values.</summary>
    internal GridFont CellFont => Cells.Font;

    /// <summary>Gets the font of the column names.</summary>
    internal GridFont NameFont => Names.Font;

    /// <summary>Gets the columns that contain times.</summary>
    internal GridMoments Moments { get; } = new();

    /// <summary>Gets laid out values.</summary>
    private GridLines Cells => _cells ??= new(new(Typeface.Default, grid.TextSize));

    /// <summary>Gets laid out names.</summary>
    private GridLines Names => _names ??= new(new(new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), grid.TextSize));

    /// <inheritdoc/>
    public void Dispose()
    {
        _cells?.Dispose();
        _names?.Dispose();
        _cells = null;
        _names = null;
        _frame.Clear();
    }

    /// <summary>Forgets the text of every cell.</summary>
    internal void Clear()
    {
        _cells?.Clear();
        _names?.Clear();
        Moments.Clear();
    }

    /// <summary>Draws one frame. Every visible row is read once.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="source">Rows.</param>
    internal void Draw(DrawingContext context, IRowSource source)
    {
        var (first, last) = grid.VisibleRows;
        ReadRows(context, source, first, last);
        Span<GridArea> areas = [grid.ScrolledArea, grid.FrozenArea];
        foreach (ref readonly var area in areas)
        {
            if (area.Last >= area.First)
            {
                DrawCells(context, area, first);
            }
        }

        DrawNumbers(context, first);
        context.FillRectangle(grid.Header ?? Brushes.Transparent, new(0, 0, grid.Bounds.Width, grid.HeaderHeight));
        foreach (ref readonly var area in areas)
        {
            if (area.Last >= area.First)
            {
                DrawNames(context, area, source.Columns.Current);
            }
        }

        Cells.Trim();
        Names.Trim();
        DrawLines(context);
    }

    /// <summary>Reads the visible rows and draws their backgrounds.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="source">Rows.</param>
    /// <param name="first">First visible row.</param>
    /// <param name="last">Last visible row.</param>
    private void ReadRows(DrawingContext context, IRowSource source, int first, int last)
    {
        _frame.Clear();
        for (var row = first; row <= last; row++)
        {
            // A list can shrink on another thread before the grid learns about it.
            _frame.Add(row < source.Count ? source.Row(row) : null);
            if ((row & 1) != 0)
            {
                context.FillRectangle(grid.Stripe ?? Brushes.Transparent, new(0, grid.Top(row), grid.Bounds.Width, grid.RowHeight));
            }
        }
    }

    /// <summary>Draws the values of some columns.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="area">Columns.</param>
    /// <param name="first">First visible row.</param>
    private void DrawCells(DrawingContext context, in GridArea area, int first)
    {
        FindMoments(area);
        using var clip = context.PushClip(area.Clip);
        DrawSelection(context, area, first);
        for (var index = 0; index < _frame.Count; index++)
        {
            var row = first + index;
            for (var position = area.First; position <= area.Last; position++)
            {
                var cell = new Rect(area.Shift + grid.Columns.Left(position), grid.Top(row), grid.Columns.Width(position), grid.RowHeight);
                if (_frame[index] is { } values)
                {
                    DrawCell(context, values, row, position, cell);
                }
                else
                {
                    DrawPlaceholder(context, row, position, cell);
                }
            }

            if (grid.Marks?.Row(row) is RowMark.Deleted)
            {
                context.FillRectangle(grid.Danger ?? Brushes.Transparent, new(area.Clip.X, grid.Top(row) + (grid.RowHeight * Half), area.Clip.Width, 1));
            }
        }

        var bottom = grid.Top(first + _frame.Count);
        for (var position = area.First; position <= area.Last; position++)
        {
            var right = area.Shift + grid.Columns.Left(position) + grid.Columns.Width(position);
            context.FillRectangle(grid.Line ?? Brushes.Transparent, new(right - 1, grid.HeaderHeight, 1, Math.Max(0, bottom - grid.HeaderHeight)));
        }

        DrawFocus(context, area);
    }

    /// <summary>Formats a value for a cell.</summary>
    /// <param name="column">Column of the result.</param>
    /// <param name="value">Stored value.</param>
    /// <returns>One line.</returns>
    private string Preview(int column, object? value) => value is null ? NullText : Moments.Preview(column, value);

    /// <summary>Looks for times of day before the first value of a column is drawn.</summary>
    /// <param name="area">Columns.</param>
    private void FindMoments(in GridArea area)
    {
        var hasNew = false;
        foreach (var values in _frame)
        {
            for (var position = area.First; values is not null && position <= area.Last; position++)
            {
                var column = grid.Columns.Model(position);
                hasNew |= column < values.Length && Moments.Learn(column, values[column]);
            }
        }

        if (hasNew)
        {
            Cells.Clear();
        }
    }

    /// <summary>Draws the selection behind the values.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="area">Columns.</param>
    /// <param name="first">First visible row.</param>
    private void DrawSelection(DrawingContext context, in GridArea area, int first)
    {
        var range = grid.Range;
        var top = Math.Max(range.Top, first);
        var bottom = Math.Min(range.Bottom, first + _frame.Count - 1);
        var left = Math.Max(range.Left, area.First);
        var right = Math.Min(range.Right, area.Last);
        if (top > bottom || left > right || grid.IsReleased)
        {
            return;
        }

        var start = grid.Columns.Left(left);
        context.FillRectangle(
            grid.Selection ?? Brushes.Transparent,
            new(area.Shift + start, grid.Top(top), grid.Columns.Left(right) + grid.Columns.Width(right) - start, (bottom - top + 1) * grid.RowHeight));
    }

    /// <summary>Draws one value.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="values">Row.</param>
    /// <param name="row">Row number.</param>
    /// <param name="position">Column position.</param>
    /// <param name="cell">Cell bounds.</param>
    private void DrawCell(DrawingContext context, object?[] values, int row, int position, in Rect cell)
    {
        var column = grid.Columns.Model(position);
        var value = column < values.Length ? values[column] : null;
        var line = Cells.Get(row, column, value, cell.Width - TotalPadding, _preview ??= Preview);
        var left = CellText.IsNumeric(value) ? cell.Right - CellPadding - line.Size.Width : cell.X + CellPadding;
        line.Draw(context, value is null ? grid.Muted : grid.Text, new(left, cell.Y + Math.Floor((cell.Height - line.Size.Height) * Half)));
        switch (grid.Marks?.Cell(row, column))
        {
            case CellMark.Changed:
            {
                context.FillRectangle(grid.Changed ?? Brushes.Transparent, new(cell.X, cell.Y, BarWidth, cell.Height));
                break;
            }

            case CellMark.Invalid:
            {
                context.DrawRectangle(new Pen(grid.Danger, FocusWidth), cell.Deflate(1));
                break;
            }
        }
    }

    /// <summary>Draws a quiet bar for a value that is loading.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="row">Row number.</param>
    /// <param name="position">Column position.</param>
    /// <param name="cell">Cell bounds.</param>
    private void DrawPlaceholder(DrawingContext context, int row, int position, in Rect cell)
    {
        var share = PlaceholderShare + (((row * RowFactor) + (position * ColumnFactor)) % PlaceholderSteps * PlaceholderStep);
        var bar = new Rect(cell.X + CellPadding, cell.Y + ((cell.Height - PlaceholderHeight) * Half), (cell.Width - TotalPadding) * share, PlaceholderHeight);
        context.DrawRectangle(grid.Line, null, bar, BarWidth, BarWidth);
    }

    /// <summary>Draws the outline of the current cell.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="area">Columns.</param>
    private void DrawFocus(DrawingContext context, in GridArea area)
    {
        var (row, position) = (grid.Range.Row, grid.Range.Column);
        if (!grid.IsFocused || grid.IsReleased || row >= (grid.Source?.Count ?? 0) || position < area.First || position > area.Last)
        {
            return;
        }

        var cell = new Rect(area.Shift + grid.Columns.Left(position), grid.Top(row), grid.Columns.Width(position), grid.RowHeight);

        // The color of a value that cannot be saved stays while its cell is current. The selection tells which cell that is.
        var outline = grid.Marks?.Cell(row, grid.Columns.Model(position)) is CellMark.Invalid ? grid.Danger : grid.Accent;
        context.DrawRectangle(new Pen(outline, FocusWidth), cell.Deflate(1));
    }

    /// <summary>Draws row numbers and the state of the rows.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="first">First visible row.</param>
    private void DrawNumbers(DrawingContext context, int first)
    {
        for (var row = first; row < first + _frame.Count; row++)
        {
            var line = Cells.Find(row, NumberColumn)
                ?? Cells.Get(row, NumberColumn, (row + 1).ToString(CultureInfo.InvariantCulture), NumberWidth, static (_, text) => (string)text!);
            var top = grid.Top(row);
            line.Draw(context, grid.Muted, new(grid.Gutter - CellPadding - line.Size.Width, top + Math.Floor((grid.RowHeight - line.Size.Height) * Half)));
            var mark = grid.Marks?.Row(row) switch
            {
                RowMark.New => grid.Added,
                RowMark.Deleted => grid.Danger,
                _ => null,
            };
            if (mark is not null)
            {
                context.FillRectangle(mark, new(0, top, BarWidth, grid.RowHeight));
            }
        }
    }

    /// <summary>Draws column names over the scrolled rows.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="area">Columns.</param>
    /// <param name="names">Column names.</param>
    private void DrawNames(DrawingContext context, in GridArea area, string[] names)
    {
        using var clip = context.PushClip(area.Clip.WithY(0));
        for (var position = area.First; position <= area.Last; position++)
        {
            var column = grid.Columns.Model(position);
            if (column >= names.Length)
            {
                return;
            }

            var left = area.Shift + grid.Columns.Left(position);
            var width = grid.Columns.Width(position);
            var reserved = DrawSort(context, column, left + width);
            var line = Names.Get(NameRow, column, names[column], width - TotalPadding - reserved, static (_, name) => CellText.Preview(name));
            line.Draw(context, grid.Text, new(left + CellPadding, Math.Floor((grid.HeaderHeight - line.Size.Height) * Half)));
            context.FillRectangle(grid.Line ?? Brushes.Transparent, new(left + width - 1, 0, 1, grid.HeaderHeight));
        }
    }

    /// <summary>Draws the sort direction, and the order when several columns are sorted.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="column">Column of the result.</param>
    /// <param name="right">Right edge of the header cell.</param>
    /// <returns>Width used by the mark.</returns>
    private double DrawSort(DrawingContext context, int column, double right)
    {
        foreach (var sort in grid.Sorts)
        {
            if (sort.Column != column)
            {
                continue;
            }

            var left = right - CellPadding - Ascending.Bounds.Width;
            var used = ArrowWidth;
            if (grid.Sorts.Count > 1)
            {
                var number = Names.Get(NameRow - 1, column, sort.Order.ToString(CultureInfo.CurrentCulture), NumberWidth, static (_, text) => (string)text!);
                left -= number.Size.Width + 1;
                used += number.Size.Width + 1;
                number.Draw(context, grid.Muted, new(right - CellPadding - number.Size.Width, Math.Floor((grid.HeaderHeight - number.Size.Height) * Half)));
            }

            using (context.PushTransform(Matrix.CreateTranslation(left, Math.Floor((grid.HeaderHeight - Ascending.Bounds.Height) * Half))))
            {
                context.DrawGeometry(grid.Accent, null, sort.Descending ? Descending : Ascending);
            }

            return used;
        }

        return 0;
    }

    /// <summary>Draws the lines that separate the header, the row numbers and the frozen columns.</summary>
    /// <param name="context">Destination.</param>
    private void DrawLines(DrawingContext context)
    {
        var brush = grid.Line ?? Brushes.Transparent;
        context.FillRectangle(brush, new(0, grid.HeaderHeight - 1, grid.Bounds.Width, 1));
        context.FillRectangle(brush, new(grid.Gutter - 1, 0, 1, grid.Bounds.Height));
        if (grid.Columns.Frozen != 0)
        {
            context.FillRectangle(grid.Muted ?? Brushes.Transparent, new(grid.Gutter + grid.Columns.FrozenWidth - 1, 0, 1, grid.Bounds.Height));
        }
    }
}
