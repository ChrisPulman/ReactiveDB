// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views;

/// <summary>Draws only the visible cells of a result, so its cost does not depend on the number of rows.</summary>
internal sealed class ResultGrid : Control, IDisposable
{
    /// <summary>Height of a row.</summary>
    internal const double RowHeight = 24;

    /// <summary>Height of the header.</summary>
    internal const double HeaderHeight = 28;

    /// <summary>Text size.</summary>
    private const double TextSize = 12.5;

    /// <summary>Space beside cell text.</summary>
    private const double CellPadding = 8;

    /// <summary>Widest automatic column.</summary>
    private const double MaximumWidth = 340;

    /// <summary>Distance from a divider that starts resizing.</summary>
    private const double GripWidth = 5;

    /// <summary>Rows measured for automatic widths.</summary>
    private const int MeasuredRows = 40;

    /// <summary>Formatted cells kept for repainting.</summary>
    private const int CacheLimit = 4096;

    /// <summary>Text shown for a missing value.</summary>
    private const string NullText = "null";

    /// <summary>Center position.</summary>
    private const double Half = 0.5;

    /// <summary>Approximate digit width relative to the text size.</summary>
    private const double DigitWidth = 0.65;

    /// <summary>Digits reserved for row numbers.</summary>
    private const int MinimumDigits = 2;

    /// <summary>Space on both sides of a cell.</summary>
    private const double TotalPadding = CellPadding * 2;

    /// <summary>Focus outline width.</summary>
    private const double FocusWidth = 2;

    /// <summary>Identifies the background.</summary>
    private static readonly StyledProperty<IBrush?> SurfaceProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Surface));

    /// <summary>Identifies the alternating row background.</summary>
    private static readonly StyledProperty<IBrush?> StripeProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Stripe));

    /// <summary>Identifies the header background.</summary>
    private static readonly StyledProperty<IBrush?> HeaderProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Header));

    /// <summary>Identifies the divider brush.</summary>
    private static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Line));

    /// <summary>Identifies the text brush.</summary>
    private static readonly StyledProperty<IBrush?> TextProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Text));

    /// <summary>Identifies the secondary text brush.</summary>
    private static readonly StyledProperty<IBrush?> MutedProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Muted));

    /// <summary>Identifies the focus brush.</summary>
    private static readonly StyledProperty<IBrush?> AccentProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Accent));

    /// <summary>Identifies the selection brush.</summary>
    private static readonly StyledProperty<IBrush?> SelectionProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Selection));

    /// <summary>Column positions.</summary>
    private readonly GridColumns _columns = new();

    /// <summary>Formatted visible cells.</summary>
    private readonly Dictionary<(int Row, int Column), FormattedText> _texts = [];

    /// <summary>Displayed rows.</summary>
    private ResultBuffer? _buffer;

    /// <summary>Rows known at the latest refresh.</summary>
    private int _rows;

    /// <summary>Scroll position.</summary>
    private Vector _offset;

    /// <summary>Selected cells.</summary>
    private GridRange _range;

    /// <summary>Column being resized, or -1.</summary>
    private int _resizing = -1;

    /// <summary>Whether the pointer is extending the selection.</summary>
    private bool _selecting;

    /// <summary>Initializes static members of the <see cref="ResultGrid"/> class.</summary>
    static ResultGrid()
    {
        AffectsRender<ResultGrid>(
            SurfaceProperty,
            StripeProperty,
            HeaderProperty,
            LineProperty,
            TextProperty,
            MutedProperty,
            AccentProperty,
            SelectionProperty,
            IsFocusedProperty);
        FocusableProperty.OverrideDefaultValue<ResultGrid>(true);
        ClipToBoundsProperty.OverrideDefaultValue<ResultGrid>(true);
    }

    /// <summary>Gets notifications that the extent, viewport or position changed.</summary>
    internal Signal<Vector> Scrolled { get; } = new();

    /// <summary>Gets cells that should be shown in full.</summary>
    internal Signal<(string Name, object? Value)> Opened { get; } = new();

    /// <summary>Gets selections to copy and whether to include column names.</summary>
    internal Signal<(GridRange Range, bool Headers)> Copying { get; } = new();

    /// <summary>Gets the background.</summary>
    internal IBrush? Surface => GetValue(SurfaceProperty);

    /// <summary>Gets the alternating row background.</summary>
    internal IBrush? Stripe => GetValue(StripeProperty);

    /// <summary>Gets the header background.</summary>
    internal IBrush? Header => GetValue(HeaderProperty);

    /// <summary>Gets the divider brush.</summary>
    internal IBrush? Line => GetValue(LineProperty);

    /// <summary>Gets the text brush.</summary>
    internal IBrush? Text => GetValue(TextProperty);

    /// <summary>Gets the secondary text brush.</summary>
    internal IBrush? Muted => GetValue(MutedProperty);

    /// <summary>Gets the focus brush.</summary>
    internal IBrush? Accent => GetValue(AccentProperty);

    /// <summary>Gets the selection brush.</summary>
    internal IBrush? Selection => GetValue(SelectionProperty);

    /// <summary>Gets the selected cells.</summary>
    internal GridRange Range => _range;

    /// <summary>Gets the size of the scrollable cells.</summary>
    internal Size Extent => new(_columns.Total, _rows * RowHeight);

    /// <summary>Gets the size of the visible cell area.</summary>
    internal Size Viewport => new(Math.Max(0, Bounds.Width - Gutter), Math.Max(0, Bounds.Height - HeaderHeight));

    /// <summary>Gets or sets the scroll position, limited to the extent.</summary>
    internal Vector Offset
    {
        get => _offset;
        set
        {
            var limited = new Vector(
                Math.Clamp(value.X, 0, Math.Max(0, Extent.Width - Viewport.Width)),
                Math.Clamp(value.Y, 0, Math.Max(0, Extent.Height - Viewport.Height)));
            if (limited == _offset)
            {
                return;
            }

            _offset = limited;
            Scrolled.OnNext(_offset);
            InvalidateVisual();
        }
    }

    /// <summary>Gets the width of the row number area.</summary>
    private double Gutter => (Math.Max(MinimumDigits, _rows.ToString(CultureInfo.InvariantCulture).Length) * TextSize * DigitWidth) + TotalPadding;

    /// <inheritdoc/>
    public void Dispose()
    {
        Scrolled.Dispose();
        Opened.Dispose();
        Copying.Dispose();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Surface ?? Brushes.Transparent, new(Bounds.Size));
        if (_buffer is not { } buffer || _columns.Count == 0)
        {
            return;
        }

        var firstColumn = _columns.At(_offset.X);
        var lastColumn = Math.Min(_columns.Count - 1, _columns.At(_offset.X + Viewport.Width));
        var firstRow = (int)(_offset.Y / RowHeight);
        var lastRow = Math.Min(_rows - 1, (int)((_offset.Y + Viewport.Height) / RowHeight));
        if (_texts.Count > CacheLimit)
        {
            _texts.Clear();
        }

        for (var row = firstRow; row <= lastRow; row++)
        {
            DrawRow(context, buffer, row, firstColumn, lastColumn);
        }

        DrawHeader(context, buffer.Columns.Current, firstColumn, lastColumn);
    }

    /// <summary>Creates a grid whose colors follow the theme.</summary>
    /// <returns>The grid.</returns>
    internal static ResultGrid Create()
    {
        var grid = new ResultGrid();
        _ = Build.Paint(grid, SurfaceProperty, Palette.Surface);
        _ = Build.Paint(grid, StripeProperty, Palette.Stripe);
        _ = Build.Paint(grid, HeaderProperty, Palette.Header);
        _ = Build.Paint(grid, LineProperty, Palette.Line);
        _ = Build.Paint(grid, TextProperty, Palette.Text);
        _ = Build.Paint(grid, MutedProperty, Palette.Muted);
        _ = Build.Paint(grid, AccentProperty, Palette.Accent);
        _ = Build.Paint(grid, SelectionProperty, Palette.Selection);
        return grid;
    }

    /// <summary>Shows another result from its first row.</summary>
    /// <param name="buffer">Rows, or null to clear the grid.</param>
    internal void Show(ResultBuffer? buffer)
    {
        _buffer = buffer;
        _columns.Clear();
        _texts.Clear();
        _range = default;
        _offset = default;
        _rows = 0;
        Update();
    }

    /// <summary>Displays rows received since the previous call.</summary>
    internal void Update()
    {
        if (_buffer is { } buffer)
        {
            _rows = buffer.Count;
            var names = buffer.Columns.Current;
            for (var column = _columns.Count; column < names.Length; column++)
            {
                _columns.Add(Measure(buffer, names[column], column));
            }
        }

        Scrolled.OnNext(_offset);
        InvalidateVisual();
    }

    /// <summary>Selects every cell.</summary>
    internal void SelectAll()
    {
        _range = new(0, 0, Math.Max(0, _rows - 1), Math.Max(0, _columns.Count - 1));
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == MutedProperty)
        {
            // Formatted text keeps its brush, so cached cells belong to the previous theme.
            _texts.Clear();
        }
        else if (change.Property == BoundsProperty)
        {
            Offset = _offset;
            Scrolled.OnNext(_offset);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        const double wheelRows = 3;
        var step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? new(e.Delta.Y, 0) : e.Delta;
        Offset -= step * (RowHeight * wheelRows);
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _ = Focus();
        var point = e.GetPosition(this);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _columns.Count == 0)
        {
            return;
        }

        e.Handled = true;
        if (point.Y < HeaderHeight)
        {
            _resizing = GripAt(point);
            return;
        }

        var (row, column) = CellAt(point);
        if (e.ClickCount > 1)
        {
            OpenCell();
            return;
        }

        _selecting = true;
        Select(row, column, (e.KeyModifiers & KeyModifiers.Shift) != 0);
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_resizing >= 0)
        {
            _columns.Resize(_resizing, point.X - Gutter + _offset.X - _columns.Left(_resizing));
            _texts.Clear();
            Scrolled.OnNext(_offset);
            InvalidateVisual();
        }
        else if (_selecting)
        {
            var (row, column) = CellAt(point);
            Select(row, column, true);
        }
        else
        {
            Cursor = point.Y < HeaderHeight && GripAt(point) >= 0 ? new(StandardCursorType.SizeWestEast) : Cursor.Default;
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _resizing = -1;
        _selecting = false;
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_rows == 0 || e.Handled)
        {
            return;
        }

        var command = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        e.Handled = command ? RunCommand(e.Key, (e.KeyModifiers & KeyModifiers.Shift) != 0) : Move(e.Key, (e.KeyModifiers & KeyModifiers.Shift) != 0);
    }

    /// <summary>Formats text with the grid font.</summary>
    /// <param name="text">Content.</param>
    /// <param name="brush">Text brush.</param>
    /// <param name="width">Available width, or infinity to measure.</param>
    /// <returns>Single-line text.</returns>
    private static FormattedText Layout(string text, IBrush? brush, double width)
    {
        var layout = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, TextSize, brush) { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        if (double.IsFinite(width))
        {
            layout.MaxTextWidth = Math.Max(1, width);
        }

        return layout;
    }

    /// <summary>Handles a shortcut.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="shift">Whether Shift is held.</param>
    /// <returns>Whether the key was used.</returns>
    private bool RunCommand(Key key, bool shift)
    {
        switch (key)
        {
            case Key.C:
            {
                Copying.OnNext((_range, shift));
                return true;
            }

            case Key.A:
            {
                SelectAll();
                return true;
            }

            case Key.Home:
            {
                Select(0, 0, shift);
                return true;
            }

            case Key.End:
            {
                Select(_rows - 1, _columns.Count - 1, shift);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Moves the current cell with the keyboard.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="extend">Whether to extend the selection.</param>
    /// <returns>Whether the key was used.</returns>
    private bool Move(Key key, bool extend)
    {
        if (key is Key.Enter)
        {
            OpenCell();
            return true;
        }

        var page = Math.Max(1, (int)(Viewport.Height / RowHeight) - 1);
        (int Rows, int Columns)? step = key switch
        {
            Key.Up => (-1, 0),
            Key.Down => (1, 0),
            Key.Left => (0, -1),
            Key.Right => (0, 1),
            Key.PageUp => (-page, 0),
            Key.PageDown => (page, 0),
            Key.Home => (0, -_columns.Count),
            Key.End => (0, _columns.Count),
            _ => null,
        };
        if (step is not { } move)
        {
            return false;
        }

        Select(_range.Row + move.Rows, _range.Column + move.Columns, extend);
        return true;
    }

    /// <summary>Selects a cell and scrolls it into view.</summary>
    /// <param name="row">Requested row.</param>
    /// <param name="column">Requested column.</param>
    /// <param name="extend">Whether to extend the selection.</param>
    private void Select(int row, int column, bool extend)
    {
        if (_rows == 0)
        {
            return;
        }

        _range = _range.MoveTo(Math.Clamp(row, 0, _rows - 1), Math.Clamp(column, 0, _columns.Count - 1), extend);
        var top = _range.Row * RowHeight;
        var left = _columns.Left(_range.Column);
        Offset = new(
            Reveal(_offset.X, left, _columns.Width(_range.Column), Viewport.Width),
            Reveal(_offset.Y, top, RowHeight, Viewport.Height));
        InvalidateVisual();

        static double Reveal(double offset, double start, double length, double view) =>
            start < offset || length > view ? start : Math.Max(offset, start + length - view);
    }

    /// <summary>Requests the full current value.</summary>
    private void OpenCell()
    {
        if (_buffer is { } buffer && _range.Row < _rows)
        {
            Opened.OnNext((buffer.Columns.Current[_range.Column], buffer.Cell(_range.Row, _range.Column)));
        }
    }

    /// <summary>Finds a cell.</summary>
    /// <param name="point">Pointer position.</param>
    /// <returns>The nearest row and column.</returns>
    private (int Row, int Column) CellAt(Point point) =>
        ((int)Math.Floor((point.Y - HeaderHeight + _offset.Y) / RowHeight), _columns.At(point.X - Gutter + _offset.X));

    /// <summary>Finds a column divider.</summary>
    /// <param name="point">Pointer position in the header.</param>
    /// <returns>The column left of the divider, or -1.</returns>
    private int GripAt(Point point)
    {
        var column = _columns.At(point.X - Gutter + _offset.X - GripWidth);
        return column < _columns.Count && Math.Abs(_columns.Left(column) + _columns.Width(column) + Gutter - _offset.X - point.X) <= GripWidth ? column : -1;
    }

    /// <summary>Selects a column width from its name and first values.</summary>
    /// <param name="buffer">Rows.</param>
    /// <param name="name">Column name.</param>
    /// <param name="column">Column.</param>
    /// <returns>The width.</returns>
    private double Measure(ResultBuffer buffer, string name, int column)
    {
        var header = Layout(name, null, double.PositiveInfinity);
        header.SetFontWeight(FontWeight.SemiBold);
        var width = header.Width;
        for (var row = 0; row < Math.Min(_rows, MeasuredRows); row++)
        {
            width = Math.Max(width, Layout(CellText.Preview(buffer.Cell(row, column)), null, double.PositiveInfinity).Width);
        }

        return Math.Ceiling(Math.Clamp(width + TotalPadding + 1, GridColumns.Minimum, MaximumWidth));
    }

    /// <summary>Draws one row and its number.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="buffer">Rows.</param>
    /// <param name="row">Row.</param>
    /// <param name="firstColumn">First visible column.</param>
    /// <param name="lastColumn">Last visible column.</param>
    private void DrawRow(DrawingContext context, ResultBuffer buffer, int row, int firstColumn, int lastColumn)
    {
        var top = HeaderHeight + (row * RowHeight) - _offset.Y;
        if ((row & 1) != 0)
        {
            context.FillRectangle(Stripe ?? Brushes.Transparent, new(0, top, Bounds.Width, RowHeight));
        }

        var cells = new Rect(Gutter, HeaderHeight, Viewport.Width, Viewport.Height);
        using (context.PushClip(cells))
        {
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                DrawCell(context, buffer, row, column, new(Gutter + _columns.Left(column) - _offset.X, top, _columns.Width(column), RowHeight));
            }
        }

        var number = Layout((row + 1).ToString(CultureInfo.InvariantCulture), Muted, double.PositiveInfinity);
        context.DrawText(number, new(Gutter - CellPadding - number.Width, top + ((RowHeight - number.Height) * Half)));
    }

    /// <summary>Draws one cell.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="buffer">Rows.</param>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <param name="area">Cell area.</param>
    private void DrawCell(DrawingContext context, ResultBuffer buffer, int row, int column, in Rect area)
    {
        if (_range.Contains(row, column))
        {
            context.FillRectangle(Selection ?? Brushes.Transparent, area);
        }

        var value = buffer.Cell(row, column);
        var text = CachedText(row, column, value, area.Width - TotalPadding);

        var left = CellText.IsNumeric(value) ? area.Right - CellPadding - text.Width : area.X + CellPadding;
        context.DrawText(text, new(left, area.Y + ((RowHeight - text.Height) * Half)));
        context.FillRectangle(Line ?? Brushes.Transparent, new(area.Right - 1, area.Y, 1, RowHeight));
        if (IsFocused && row == _range.Row && column == _range.Column)
        {
            context.DrawRectangle(new Pen(Accent, FocusWidth), area.Deflate(1));
        }
    }

    /// <summary>Formats a cell once while it stays visible.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <param name="value">Stored value.</param>
    /// <param name="width">Text width.</param>
    /// <returns>Formatted text.</returns>
    private FormattedText CachedText(int row, int column, object? value, double width)
    {
        ref var text = ref CollectionsMarshal.GetValueRefOrAddDefault(_texts, (row, column), out _);
        return text ??= value is null ? Layout(NullText, Muted, width) : Layout(CellText.Preview(value), Text, width);
    }

    /// <summary>Draws the column names over the scrolled rows.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="names">Column names.</param>
    /// <param name="firstColumn">First visible column.</param>
    /// <param name="lastColumn">Last visible column.</param>
    private void DrawHeader(DrawingContext context, string[] names, int firstColumn, int lastColumn)
    {
        context.FillRectangle(Header ?? Brushes.Transparent, new(0, 0, Bounds.Width, HeaderHeight));
        context.FillRectangle(Line ?? Brushes.Transparent, new(0, HeaderHeight - 1, Bounds.Width, 1));
        context.FillRectangle(Line ?? Brushes.Transparent, new(Gutter - 1, 0, 1, Bounds.Height));
        var area = new Rect(Gutter, 0, Viewport.Width, HeaderHeight);
        using var clip = context.PushClip(area);
        for (var column = firstColumn; column <= lastColumn; column++)
        {
            var left = Gutter + _columns.Left(column) - _offset.X;
            var text = Layout(names[column], Text, _columns.Width(column) - TotalPadding);
            text.SetFontWeight(FontWeight.SemiBold);
            context.DrawText(text, new(left + CellPadding, (HeaderHeight - text.Height) * Half));
            context.FillRectangle(Line ?? Brushes.Transparent, new(left + _columns.Width(column) - 1, 0, 1, HeaderHeight));
        }
    }
}
