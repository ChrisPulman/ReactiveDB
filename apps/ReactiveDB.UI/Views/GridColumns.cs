// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Width, visibility, order and position of the columns of a grid. Positions count the columns that are not hidden.</summary>
internal sealed class GridColumns
{
    /// <summary>Narrowest column.</summary>
    internal const double Minimum = 40;

    /// <summary>Largest part of the view that frozen columns can use. Beyond it, the scrolled columns could not be reached.</summary>
    private const double FrozenShare = 0.7;

    /// <summary>State of each column of the result.</summary>
    private readonly List<GridColumn> _columns = [];

    /// <summary>Every column of the result in display order, including hidden ones.</summary>
    private readonly List<int> _order = [];

    /// <summary>Columns of the result that are visible, in display order.</summary>
    private readonly List<int> _shown = [];

    /// <summary>Number of visible columns before each column of the result.</summary>
    private readonly List<int> _positions = [];

    /// <summary>Right edge of each visible column, relative to the first.</summary>
    private readonly List<double> _edges = [];

    /// <summary>Number of columns in display order that stay at the left, including hidden ones.</summary>
    private int _frozen;

    /// <summary>Gets the number of visible columns.</summary>
    internal int Count => _edges.Count;

    /// <summary>Gets the number of columns, including hidden ones.</summary>
    internal int All => _columns.Count;

    /// <summary>Gets every column of the result in display order, including hidden ones.</summary>
    internal IReadOnlyList<int> Order => _order;

    /// <summary>Gets the last column of the result that stays at the left, or -1 when every column scrolls.</summary>
    internal int LastFrozen => _frozen == 0 ? -1 : _order[_frozen - 1];

    /// <summary>Gets the combined width.</summary>
    internal double Total => _edges.Count == 0 ? 0 : _edges[^1];

    /// <summary>Gets or sets the width of the visible area.</summary>
    internal double View { get; set; } = double.PositiveInfinity;

    /// <summary>Gets the number of visible columns that stay at the left.</summary>
    internal int Frozen
    {
        get
        {
            var count = _frozen < _order.Count ? _positions[_order[_frozen]] : Count;
            return _frozen == 0 || count == 0 || _edges[count - 1] > View * FrozenShare ? 0 : count;
        }
    }

    /// <summary>Gets the width of the columns that stay at the left.</summary>
    internal double FrozenWidth => Left(Frozen);

    /// <summary>Removes every column.</summary>
    internal void Clear()
    {
        _columns.Clear();
        _order.Clear();
        _shown.Clear();
        _positions.Clear();
        _edges.Clear();
        _frozen = 0;
    }

    /// <summary>Appends a visible column.</summary>
    /// <param name="width">Expected width.</param>
    internal void Add(double width)
    {
        _positions.Add(_shown.Count);
        _order.Add(_columns.Count);
        _shown.Add(_columns.Count);
        _columns.Add(new(width));
        _edges.Add(Total + width);
    }

    /// <summary>Gets the column of the result at a position.</summary>
    /// <param name="position">Position of a visible column.</param>
    /// <returns>The column.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Model(int position) => _shown[position];

    /// <summary>Gets the state of a column.</summary>
    /// <param name="position">Position of a visible column.</param>
    /// <returns>The state.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal GridColumn State(int position) => _columns[_shown[position]];

    /// <summary>Gets the state of a column that can be hidden.</summary>
    /// <param name="column">Column of the result.</param>
    /// <returns>The state.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal GridColumn StateOf(int column) => _columns[column];

    /// <summary>Finds the position of a column.</summary>
    /// <param name="column">Column of the result.</param>
    /// <returns>Its position, or the position of the next visible column when it is hidden.</returns>
    internal int PositionOf(int column) => column < _positions.Count ? _positions[column] : Count;

    /// <summary>Gets a left edge.</summary>
    /// <param name="position">Position, which can be one after the last column.</param>
    /// <returns>Distance from the first column.</returns>
    internal double Left(int position) => position == 0 ? 0 : _edges[position - 1];

    /// <summary>Gets a width.</summary>
    /// <param name="position">Position.</param>
    /// <returns>The width.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal double Width(int position) => _edges[position] - Left(position);

    /// <summary>Finds the column at a distance from the first one.</summary>
    /// <param name="distance">Distance.</param>
    /// <returns>The position, or <see cref="Count"/> beyond the last column.</returns>
    internal int At(double distance)
    {
        var index = _edges.BinarySearch(distance);
        return index < 0 ? ~index : index + 1;
    }

    /// <summary>Changes a width and moves the columns after it.</summary>
    /// <param name="position">Position.</param>
    /// <param name="width">Requested width.</param>
    internal void Resize(int position, double width)
    {
        var change = Math.Max(Minimum, width) - Width(position);
        if (change == 0)
        {
            return;
        }

        State(position).Width += change;
        for (var index = position; index < _edges.Count; index++)
        {
            _edges[index] += change;
        }
    }

    /// <summary>Hides a column. The last visible one stays.</summary>
    /// <param name="column">Column of the result.</param>
    internal void Hide(int column)
    {
        if (_shown.Count == 1)
        {
            return;
        }

        _columns[column].IsHidden = true;
        Place();
    }

    /// <summary>Shows every column again.</summary>
    internal void ShowAll()
    {
        foreach (var column in _columns)
        {
            column.IsHidden = false;
        }

        Place();
    }

    /// <summary>Changes the order and the visibility of every column.</summary>
    /// <param name="order">Every column of the result exactly once.</param>
    /// <param name="hidden">Columns of the result that are not shown. At least one column must remain.</param>
    /// <param name="frozen">Last column of the result that stays at the left, or -1 to let every column scroll.</param>
    /// <exception cref="ArgumentException">A column is missing or no column remains.</exception>
    internal void Arrange(IReadOnlyList<int> order, IReadOnlySet<int> hidden, int frozen)
    {
        if (order.Count != _columns.Count || hidden.Count >= order.Count)
        {
            throw new ArgumentException("Every column must have a place, and at least one must be visible.", nameof(order));
        }

        _order.Clear();
        _order.AddRange(order);
        foreach (var column in order)
        {
            _columns[column].IsHidden = hidden.Contains(column);
        }

        Place();
        Freeze(frozen);
    }

    /// <summary>Keeps columns at the left.</summary>
    /// <param name="column">Last column of the result that stays, or -1 to let every column scroll.</param>
    internal void Freeze(int column) => _frozen = column < 0 ? 0 : _order.IndexOf(column) + 1;

    /// <summary>Forgets every width, for example after the text size changed. Order and visibility stay.</summary>
    /// <param name="width">Gets the expected width of a column of the result.</param>
    internal void Measure(Func<int, double> width)
    {
        for (var column = 0; column < _columns.Count; column++)
        {
            _columns[column] = new(width(column)) { IsHidden = _columns[column].IsHidden };
        }

        Place();
    }

    /// <summary>Calculates every position and edge.</summary>
    private void Place()
    {
        _shown.Clear();
        _edges.Clear();
        foreach (var column in _order)
        {
            _positions[column] = _shown.Count;
            if (_columns[column].IsHidden)
            {
                continue;
            }

            _shown.Add(column);
            _edges.Add(Total + _columns[column].Width);
        }
    }
}
