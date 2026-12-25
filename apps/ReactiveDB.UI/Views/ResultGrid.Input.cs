// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views;

/// <content>Pointer, keyboard and context menu.</content>
internal sealed partial class ResultGrid
{
    /// <summary>Distance from a divider that starts resizing.</summary>
    private const double GripWidth = 5;

    /// <summary>Rows moved by one step of the wheel.</summary>
    private const double WheelRows = 3;

    /// <summary>Position reported for the row numbers.</summary>
    private const int NumberPosition = -1;

    /// <summary>Row reported for the column names.</summary>
    private const int NameRow = -1;

    /// <summary>Cursor over a divider.</summary>
    private static readonly Cursor ResizeCursor = new(StandardCursorType.SizeWestEast);

    /// <summary>Position of the column being resized, or -1.</summary>
    private int _resizing = -1;

    /// <summary>Position of the pressed column name, or -1.</summary>
    private int _pressed = -1;

    /// <summary>What a moving pointer selects, or null.</summary>
    private GridTargetKind? _selecting;

    /// <summary>Open context menu.</summary>
    private ContextMenu? _menu;

    /// <summary>Gets or sets the function that creates the context menu of a place. An empty list opens nothing.</summary>
    internal Func<GridTarget, IReadOnlyList<Control>>? Menu { get; set; }

    /// <summary>Finds the cell below a point.</summary>
    /// <param name="point">Point in the grid.</param>
    /// <returns>Row and column of the result, or null outside the cells.</returns>
    internal (int Row, int Column)? CellAt(Point point)
    {
        var (row, position) = HitTest(point);
        return row >= 0 && row < _rows && position >= 0 && position < _columns.Count ? (row, _columns.Model(position)) : null;
    }

    /// <summary>Checks whether a point is on a row: on one of its cells or on its number.</summary>
    /// <param name="point">Point in the grid.</param>
    /// <returns>Whether there is a row.</returns>
    internal bool HasRowAt(Point point)
    {
        var (row, _) = HitTest(point);
        return row >= 0 && row < _rows;
    }

    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var step = (e.KeyModifiers & KeyModifiers.Shift) != 0 && e.Delta.X == 0 ? new(e.Delta.Y, 0) : e.Delta;
        var earlier = Offset;
        Offset -= step * (RowHeight * WheelRows);

        // At its end the grid leaves the wheel to the dialog or page around it.
        e.Handled = Offset != earlier;
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!ReferenceEquals(e.Source, this))
        {
            return;
        }

        _ = Focus();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _columns.Count == 0)
        {
            return;
        }

        e.Handled = true;
        var point = e.GetPosition(this);
        var extend = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        var (row, position) = HitTest(point);
        if (row == NameRow)
        {
            PressHeader(point, position, e.ClickCount);
        }
        else if (position == NumberPosition)
        {
            _selecting = GridTargetKind.Row;
            SelectRow(row, extend);
        }
        else if (e.ClickCount > 1)
        {
            Activate(null);
        }
        else
        {
            _selecting = GridTargetKind.Cell;
            Select(row, position, extend);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_resizing >= 0)
        {
            _columns.Resize(_resizing, point.X - CellBounds(0, _resizing).X);
            _columns.State(_resizing).Measured = int.MaxValue;
            Update();
        }
        else if (_selecting is GridTargetKind.Row)
        {
            SelectRow(RowAt(point), true);
        }
        else if (_selecting is not null)
        {
            Select(RowAt(point), PositionAt(point), true);
        }
        else
        {
            var cursor = point.Y < HeaderHeight && GripAt(point) >= 0 ? ResizeCursor : Cursor.Default;
            if (!ReferenceEquals(Cursor, cursor))
            {
                Cursor = cursor;
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var pressed = _pressed;
        _resizing = -1;
        _pressed = -1;
        _selecting = null;
        if (pressed < 0 || HitTest(e.GetPosition(this)) != (NameRow, pressed))
        {
            return;
        }

        if (HeaderPressed.HasObservers)
        {
            HeaderPressed.OnNext((_columns.Model(pressed), (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Shift)) != 0));
        }
        else
        {
            SetRange(new(Math.Max(0, _rows - 1), pressed, 0, pressed));
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _resizing = -1;
        _pressed = -1;
        _selecting = null;
    }

    /// <inheritdoc/>
    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (!IsEditable || e.Handled || _rows == 0 || !ReferenceEquals(e.Source, this) || e.Text is not { Length: > 0 } text || char.IsControl(text[0]))
        {
            return;
        }

        e.Handled = true;
        Activate(text);
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_rows == 0 || e.Handled || !ReferenceEquals(e.Source, this))
        {
            return;
        }

        if (e is { Key: Key.F10, KeyModifiers: KeyModifiers.Shift })
        {
            // The base class waits for the release and misses the key when Shift is released first.
            e.Handled = OpenMenu(null);
            return;
        }

        var command = Gestures.IsCommand(e.KeyModifiers);
        e.Handled = command ? RunCommand(e.Key, (e.KeyModifiers & KeyModifiers.Shift) != 0) : Move(e.Key, (e.KeyModifiers & KeyModifiers.Shift) != 0);
    }

    /// <summary>Calculates the smallest movement that shows an interval.</summary>
    /// <param name="offset">Present position.</param>
    /// <param name="start">Start of the interval.</param>
    /// <param name="length">Length of the interval.</param>
    /// <param name="view">Visible length.</param>
    /// <returns>New position.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static double Reveal(double offset, double start, double length, double view) =>
        start < offset || length > view ? start : Math.Max(offset, start + length - view);

    /// <summary>Handles a shortcut.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="shift">Whether Shift is held.</param>
    /// <returns>Whether the key was used.</returns>
    private bool RunCommand(Key key, bool shift)
    {
        switch (key)
        {
            case Key.C when IsReleased:
            {
                Refuse();
                return true;
            }

            case Key.C:
            {
                Copying.OnNext(shift ? CopyStyle.Headers : CopyStyle.Plain);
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

            case Key.Up:
            {
                Select(0, _range.Column, shift);
                return true;
            }

            case Key.Down:
            {
                Select(_rows - 1, _range.Column, shift);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Moves the current cell with the keyboard, or opens it.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="extend">Whether to extend the selection.</param>
    /// <returns>Whether the key was used.</returns>
    private bool Move(Key key, bool extend)
    {
        if (key is Key.Enter || (key is Key.F2 && IsEditable))
        {
            Activate(null);
            return true;
        }

        if (IsReleased && key is >= Key.PageUp and <= Key.Down)
        {
            SetRange(_range);
            Reveal();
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

    /// <summary>Starts resizing, fits a column or selects everything from the corner.</summary>
    /// <param name="point">Pointer position.</param>
    /// <param name="position">Column position.</param>
    /// <param name="clicks">Number of clicks.</param>
    private void PressHeader(Point point, int position, int clicks)
    {
        var grip = GripAt(point);
        if (grip >= 0 && clicks > 1)
        {
            FitColumn(_columns.Model(grip));
        }
        else if (grip >= 0)
        {
            _resizing = grip;
        }
        else if (position == NumberPosition)
        {
            SelectAll();
        }
        else
        {
            _pressed = position < _columns.Count ? position : -1;
        }
    }

    /// <summary>Selects a cell and scrolls it into view.</summary>
    /// <param name="row">Requested row.</param>
    /// <param name="position">Requested column position.</param>
    /// <param name="extend">Whether to extend the selection.</param>
    private void Select(int row, int position, bool extend)
    {
        if (_rows == 0 || _columns.Count == 0)
        {
            return;
        }

        SetRange(_range.MoveTo(Math.Clamp(row, 0, _rows - 1), Math.Clamp(position, 0, _columns.Count - 1), extend && !IsReleased));
        Reveal();
    }

    /// <summary>Selects a complete row without moving sideways.</summary>
    /// <param name="row">Requested row.</param>
    /// <param name="extend">Whether to extend the selected rows.</param>
    private void SelectRow(int row, bool extend)
    {
        if (_rows == 0)
        {
            return;
        }

        var current = Math.Clamp(row, 0, _rows - 1);
        SetRange(new(extend && !IsReleased ? _range.AnchorRow : current, _columns.Count - 1, current, 0));
        Offset = _offset.WithY(Reveal(_offset.Y, current * RowHeight, RowHeight, Viewport.Height));
    }

    /// <summary>Changes the selection and tells subscribers and screen readers.</summary>
    /// <param name="range">Selected cells.</param>
    private void SetRange(GridRange range)
    {
        if (range == _range && !IsReleased)
        {
            return;
        }

        var peer = ControlAutomationPeer.FromElement(this) as ResultGridPeer;
        var before = peer?.Value;
        IsReleased = false;
        Selections++;
        _range = range;
        _restoring = null;
        InvalidateVisual();
        Selected.OnNext(range);
        peer?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, peer.Value);
    }

    /// <summary>Scrolls the current cell into view.</summary>
    private void Reveal()
    {
        // The widths depend on the rows in view, so those come first.
        Offset = _offset.WithY(Reveal(_offset.Y, _range.Row * RowHeight, RowHeight, Viewport.Height));
        _sample.Clear();
        MeasureColumn(_range.Column);
        Offset = _offset.WithX(ShowColumn(_range.Column));
    }

    /// <summary>Finds the position that shows a column at the right side, after measuring the columns that will be visible with it.</summary>
    /// <param name="position">Column position.</param>
    /// <returns>New horizontal position.</returns>
    private double ShowColumn(int position)
    {
        if (RevealColumn(position) <= _offset.X)
        {
            return RevealColumn(position);
        }

        var space = Viewport.Width - _columns.FrozenWidth;
        for (var index = position; index >= _columns.Frozen && space > 0; index--)
        {
            MeasureColumn(index);
            space -= _columns.Width(index);
        }

        return RevealColumn(position);
    }

    /// <summary>Calculates the smallest movement that shows a column beside the frozen ones.</summary>
    /// <param name="position">Column position.</param>
    /// <returns>New horizontal position.</returns>
    private double RevealColumn(int position)
    {
        var frozen = _columns.FrozenWidth;
        return position < _columns.Frozen
            ? _offset.X
            : Reveal(_offset.X + frozen, _columns.Left(position), _columns.Width(position), Viewport.Width - frozen) - frozen;
    }

    /// <summary>Requests an edit, or the full current value when editing is off.</summary>
    /// <param name="text">First typed characters, or null.</param>
    private void Activate(string? text)
    {
        if (_source is not { } source || Current is not { } cell)
        {
            Refuse();
            return;
        }

        if (IsEditable)
        {
            EditRequested.OnNext(new(cell.Row, cell.Column, text));
        }
        else if (cell.Row < source.Count && source.Row(cell.Row) is { } values)
        {
            Opened.OnNext((_names[cell.Column], cell.Column < values.Length ? values[cell.Column] : null));
        }
        else
        {
            Refused.OnNext(EditBuffer.Loading);
        }
    }

    /// <summary>Says that a key needs a selected row, when nothing is selected although there are rows.</summary>
    private void Refuse()
    {
        if (IsReleased && _rows != 0)
        {
            Refused.OnNext(NothingSelected);
        }
    }

    /// <summary>Opens the context menu for a right click or the menu key.</summary>
    /// <param name="sender">Grid.</param>
    /// <param name="e">Request details.</param>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e) =>
        e.Handled |= ReferenceEquals(e.Source, this) && OpenMenu(e.TryGetPosition(this, out var point) ? point : null);

    /// <summary>Opens the context menu at the pointer, or at the current cell for the keyboard.</summary>
    /// <param name="point">Pointer position, or null for the keyboard.</param>
    /// <returns>Whether there was something to choose.</returns>
    private bool OpenMenu(Point? point)
    {
        if (Menu is not { } create || _columns.Count == 0 || (point is null && Current is null))
        {
            return false;
        }

        var menu = new ContextMenu();
        GridTarget target;
        if (point is { } place)
        {
            target = TargetAt(place);
        }
        else
        {
            Reveal();
            target = new(GridTargetKind.Cell, _range.Row, _columns.Model(_range.Column), _range);
            menu.Placement = PlacementMode.AnchorAndGravity;
            menu.PlacementAnchor = PopupAnchor.BottomLeft;
            menu.PlacementGravity = PopupGravity.BottomRight;
            menu.PlacementRect = CellBounds(_range.Row, _range.Column).Intersect(new(Bounds.Size));
        }

        var items = create(target);
        if (items.Count == 0)
        {
            return false;
        }

        _menu?.Close();
        _menu = menu;
        menu.ItemsSource = items;
        menu.Open(this);
        return true;
    }

    /// <summary>Finds the place below the pointer. A cell or row outside the selection is selected.</summary>
    /// <param name="point">Pointer position.</param>
    /// <returns>The place.</returns>
    private GridTarget TargetAt(Point point)
    {
        var (row, position) = HitTest(point);
        if (row == NameRow || _rows == 0)
        {
            var header = Math.Clamp(position, 0, _columns.Count - 1);
            return new(GridTargetKind.Header, -1, _columns.Model(header), _range);
        }

        row = Math.Min(row, _rows - 1);
        if (position == NumberPosition)
        {
            if (IsReleased || row < _range.Top || row > _range.Bottom || _range.Right - _range.Left + 1 < _columns.Count)
            {
                SelectRow(row, false);
            }

            return new(GridTargetKind.Row, row, -1, _range);
        }

        position = Math.Min(position, _columns.Count - 1);
        if (IsReleased || !_range.Contains(row, position))
        {
            Select(row, position, false);
        }

        return new(GridTargetKind.Cell, row, _columns.Model(position), _range);
    }

    /// <summary>Finds the row and column below the pointer.</summary>
    /// <param name="point">Pointer position.</param>
    /// <returns>Row or <see cref="NameRow"/>, and position or <see cref="NumberPosition"/>. Both can lie beyond the last one.</returns>
    private (int Row, int Position) HitTest(Point point) =>
        (point.Y < HeaderHeight ? NameRow : RowAt(point), point.X < Gutter ? NumberPosition : PositionAt(point));

    /// <summary>Finds the row at a height.</summary>
    /// <param name="point">Pointer position.</param>
    /// <returns>The row, which can lie outside the result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int RowAt(Point point) => (int)Math.Floor((point.Y - HeaderHeight + _offset.Y) / RowHeight);

    /// <summary>Finds the column at a horizontal position.</summary>
    /// <param name="point">Pointer position.</param>
    /// <returns>The position, which can lie beyond the last column.</returns>
    private int PositionAt(Point point)
    {
        var distance = point.X - Gutter;
        return _columns.At(distance < _columns.FrozenWidth ? distance : distance + _offset.X);
    }

    /// <summary>Finds a column divider.</summary>
    /// <param name="point">Pointer position in the header.</param>
    /// <returns>Position of the column left of the divider, or -1.</returns>
    private int GripAt(Point point)
    {
        var position = PositionAt(point.WithX(point.X - GripWidth));
        return position < _columns.Count && Math.Abs(CellBounds(0, position).Right + 1 - point.X) <= GripWidth ? position : -1;
    }
}
