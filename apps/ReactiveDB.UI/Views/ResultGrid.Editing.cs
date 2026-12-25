// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ReactiveDB.UI.Views;

/// <content>Controls placed over a cell.</content>
internal sealed partial class ResultGrid
{
    /// <summary>Control over a cell, or null.</summary>
    private Control? _editor;

    /// <summary>Cell below the control, as row and column of the result.</summary>
    private (int Row, int Column) _edited;

    /// <summary>Gets or sets a value indicating whether F2, a double click and typing raise <see cref="EditRequested"/>.</summary>
    internal bool IsEditable { get; set; }

    /// <summary>Gets the control placed over a cell, or null.</summary>
    internal Control? Editor => _editor;

    /// <summary>
    /// Places a control over a cell, scrolls it into view and gives it the keyboard.
    /// It follows the cell until <see cref="CloseEditor"/> is called, and covers the next cells when its content needs more space.
    /// </summary>
    /// <param name="editor">Control without a parent. Its smallest size is removed, so that it fits.</param>
    /// <param name="row">Row.</param>
    /// <param name="column">Column of the result.</param>
    internal void ShowEditor(Control editor, int row, int column)
    {
        CloseEditor();
        Select(row, column);
        editor.MinWidth = 0;
        editor.MinHeight = 0;
        _edited = (row, column);
        _editor = editor;
        LogicalChildren.Add(editor);
        VisualChildren.Add(editor);
        InvalidateMeasure();
        _ = editor.Focus();
    }

    /// <summary>Moves the control to the same column of another row.</summary>
    /// <param name="row">Row.</param>
    internal void MoveEditor(int row)
    {
        _edited.Row = row;
        InvalidateMeasure();
    }

    /// <summary>Removes the control over a cell and returns the keyboard to the grid when the control had it.</summary>
    internal void CloseEditor()
    {
        if (_editor is not { } editor)
        {
            return;
        }

        // An open list has the keyboard in its own window.
        var focused = FocusFinder.IsWithin(editor);
        _editor = null;
        _ = VisualChildren.Remove(editor);
        _ = LogicalChildren.Remove(editor);
        if (focused)
        {
            _ = Focus();
        }
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (_editor is { } editor)
        {
            var position = _columns.PositionOf(_edited.Column);
            var cell = CellBounds(_edited.Row, position);
            var space = Math.Min(MaximumWidth, CellClip(position).Right - cell.X);
            editor.Measure(new(Math.Max(cell.Width, space), cell.Height));
        }

        return default;
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_editor is { } editor)
        {
            var position = _columns.PositionOf(_edited.Column);
            var cell = CellBounds(_edited.Row, position);
            cell = cell.WithWidth(Math.Max(cell.Width, editor.DesiredSize.Width));
            var visible = cell.Intersect(CellClip(position));

            // A cell outside the view keeps its control, because hiding the control would take the keyboard away from it.
            editor.Clip = new RectangleGeometry(visible.Translate(-cell.Position));
            editor.Arrange(cell);
        }

        return finalSize;
    }

    /// <summary>Gets the bounds of a cell without its divider.</summary>
    /// <param name="row">Row.</param>
    /// <param name="position">Column position.</param>
    /// <returns>Bounds in the grid.</returns>
    private Rect CellBounds(int row, int position)
    {
        if (position >= _columns.Count)
        {
            return default;
        }

        var shift = position < _columns.Frozen ? Gutter : Gutter - _offset.X;
        return new(shift + _columns.Left(position), Top(row), _columns.Width(position) - 1, RowHeight);
    }

    /// <summary>Gets the part of the grid where a column is drawn.</summary>
    /// <param name="position">Column position.</param>
    /// <returns>Bounds in the grid.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Rect CellClip(int position) => position < _columns.Frozen ? FrozenArea.Clip : ScrolledArea.Clip;
}
