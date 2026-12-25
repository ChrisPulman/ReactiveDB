// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Views;

/// <content>Widths, visibility and frozen columns.</content>
internal sealed partial class ResultGrid
{
    /// <summary>Distance that nobody can see.</summary>
    private const double SmallestMove = 0.01;

    /// <summary>Growth of a source after which its columns are measured again.</summary>
    private const int GrowthFactor = 2;

    /// <summary>Columns of a result whose last row is not measured.</summary>
    private const int WideColumns = 256;

    /// <summary>Rows used to measure the columns that became visible.</summary>
    private readonly List<object?[]> _sample = [];

    /// <summary>Hides a column. The last visible one stays.</summary>
    /// <param name="column">Column of the result.</param>
    internal void HideColumn(int column)
    {
        CloseEditor();
        _columns.Hide(column);
        Update();
        Selected.OnNext(_range);
    }

    /// <summary>Shows every hidden column again.</summary>
    internal void ShowColumns()
    {
        CloseEditor();
        _columns.ShowAll();
        Update();
        Selected.OnNext(_range);
    }

    /// <summary>Changes the order and the visibility of every column.</summary>
    /// <param name="order">Every column of the result exactly once.</param>
    /// <param name="hidden">Columns of the result that are not shown. At least one column must remain.</param>
    /// <param name="frozen">Last column of the result that stays at the left, or -1 to let every column scroll.</param>
    internal void ArrangeColumns(IReadOnlyList<int> order, IReadOnlySet<int> hidden, int frozen)
    {
        CloseEditor();
        var current = Current;
        _columns.Arrange(order, hidden, frozen);
        if (current is { } cell)
        {
            var position = _columns.PositionOf(cell.Column);
            Selections++;
            _range = new(cell.Row, position, cell.Row, position);
        }

        Update();
        Selected.OnNext(_range);
    }

    /// <summary>Keeps the columns up to and including one at the left while the others scroll.</summary>
    /// <param name="column">Last column that stays, or -1 to let every column scroll.</param>
    internal void FreezeColumns(int column)
    {
        _columns.Freeze(column);
        Update();
    }

    /// <summary>Makes a column wide enough for its name and the visible values.</summary>
    /// <param name="column">Column of the result.</param>
    internal void FitColumn(int column)
    {
        var position = _columns.PositionOf(column);
        if (position >= _columns.Count || _columns.Model(position) != column)
        {
            return;
        }

        _sample.Clear();
        ReadSample(int.MaxValue);
        _columns.Resize(position, Math.Min(MaximumFit, Math.Max(NameWidth(column), ValueWidth(column, _sample.Count))));
        _columns.State(position).Measured = int.MaxValue;
        Update();
    }

    /// <summary>Counts the digits of the last row number, on which the width of counters depends.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <returns>Digits before the first one.</returns>
    private static int Digits(int rows) => (int)Math.Log10(Math.Max(1, rows));

    /// <summary>Translates positions to columns of the result.</summary>
    /// <param name="first">First position.</param>
    /// <param name="last">Last position.</param>
    /// <returns>The columns.</returns>
    private int[] ModelColumns(int first, int last)
    {
        var columns = new int[Math.Max(0, last - first + 1)];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = _columns.Model(first + index);
        }

        return columns;
    }

    /// <summary>Selects widths for the visible columns from their first loaded values. Other columns are measured when they appear.</summary>
    private void MeasureVisible()
    {
        if (_rows == 0 || _columns.Count == 0 || Viewport.Width == 0)
        {
            return;
        }

        _sample.Clear();
        for (var position = 0; position < _columns.Frozen; position++)
        {
            MeasureColumn(position);
        }

        // The widths found on the way decide which column is the last visible one.
        for (var position = _columns.At(_offset.X + _columns.FrozenWidth); position < _columns.Count && _columns.Left(position) < _offset.X + Viewport.Width; position++)
        {
            MeasureColumn(position);
        }
    }

    /// <summary>Measures the visible columns with rows that have just arrived. The current column stays in view when columns before it become wider.</summary>
    private void MeasureArrived()
    {
        var position = _range.Column;
        var wasShown = position < _columns.Count && IsShown(position);
        MeasureVisible();
        if (!wasShown || IsShown(position))
        {
            return;
        }

        _offset = Limit(_offset.WithX(ShowColumn(position)));
        MeasureVisible();
    }

    /// <summary>Checks whether a column is in view, as far as it fits.</summary>
    /// <param name="position">Column position.</param>
    /// <returns>Whether nothing has to move to show it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsShown(int position) => Math.Abs(RevealColumn(position) - _offset.X) < SmallestMove;

    /// <summary>Selects a width from the name and loaded values. The width only grows while more rows arrive.</summary>
    /// <param name="position">Column position.</param>
    private void MeasureColumn(int position)
    {
        var state = _columns.State(position);
        var seen = VisibleRows.Last + 1;

        // Counters and dates are longer in later rows, and those of a large table are only read when they become visible.
        var grown = _rows / GrowthFactor >= state.Rows || Digits(_rows) != Digits(state.Rows) || Digits(seen) > Digits(state.Seen);
        if (state.Measured == int.MaxValue || (state.Measured >= MeasuredRows && !grown))
        {
            return;
        }

        ReadSample(MeasuredRows);
        if (_sample.Count == 0 || (_sample.Count <= state.Measured && !grown))
        {
            return;
        }

        var column = _columns.Model(position);
        var width = Math.Clamp(Math.Max(NameWidth(column), ValueWidth(column, MeasuredTexts)), GridColumns.Minimum, WidthLimit(position));
        _columns.Resize(position, state.Measured == 0 ? width : Math.Max(width, state.Width));
        state.Measured = _sample.Count;
        state.Rows = _rows;
        state.Seen = Math.Max(state.Seen, seen);
    }

    /// <summary>Returns the largest width that a column gets by itself.</summary>
    /// <param name="position">Column position.</param>
    /// <returns>The free space for the last column of a list that ends with a long text, otherwise the usual limit.</returns>
    private double WidthLimit(int position) =>
        WidensLast && position == _columns.Count - 1 ? Math.Max(MaximumWidth, _columns.View - _columns.Left(position)) : MaximumWidth;

    /// <summary>Collects loaded rows once for all columns: visible ones, and the last one of the source, where counters and dates are longest.</summary>
    /// <param name="limit">Most rows to collect.</param>
    private void ReadSample(int limit)
    {
        if (_sample.Count != 0 || _source is not { } source)
        {
            return;
        }

        var (first, last) = VisibleRows;
        for (var row = first; row <= last && _sample.Count < limit; row++)
        {
            AddSample(source, row);
        }

        // A page of a very wide result is large, so only the visible rows are read from it.
        if (last < _rows - 1 && _names.Length <= WideColumns)
        {
            AddSample(source, _rows - 1);
        }
    }

    /// <summary>Collects a row that is loaded.</summary>
    /// <param name="source">Rows.</param>
    /// <param name="row">Row, which a changing source can have removed.</param>
    private void AddSample(IRowSource source, int row)
    {
        if (row < source.Count && source.Loaded(row) is { } values)
        {
            _sample.Add(values);
        }
    }

    /// <summary>Measures a column name with the space for a sort mark.</summary>
    /// <param name="column">Column of the result.</param>
    /// <returns>Width of the header cell.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private double NameWidth(int column) => Math.Ceiling(Painter.NameFont.Estimate(CellText.Preview(_names[column])) + GridPainter.TotalPadding + GridPainter.MarkWidth);

    /// <summary>Measures the longest collected values of a column.</summary>
    /// <param name="column">Column of the result.</param>
    /// <param name="texts">Number of values to measure.</param>
    /// <returns>Width of the widest cell.</returns>
    private double ValueWidth(int column, int texts)
    {
        var longest = new PriorityQueue<string, int>();
        foreach (var values in _sample)
        {
            var text = column < values.Length ? Moments.Preview(column, values[column]) : string.Empty;
            longest.Enqueue(text, text.Length);
            if (longest.Count > texts)
            {
                _ = longest.Dequeue();
            }
        }

        var width = 0.0;
        while (longest.TryDequeue(out var text, out _))
        {
            width = Math.Max(width, Painter.CellFont.Measure(text));
        }

        return Math.Ceiling(width + GridPainter.TotalPadding + 1);
    }
}
