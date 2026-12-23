// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Column positions of a result grid.</summary>
internal sealed class GridColumns
{
    /// <summary>Narrowest column.</summary>
    internal const double Minimum = 40;

    /// <summary>Right edge of each column, relative to the first.</summary>
    private readonly List<double> _edges = [];

    /// <summary>Gets the number of measured columns.</summary>
    internal int Count => _edges.Count;

    /// <summary>Gets the combined width.</summary>
    internal double Total => _edges.Count == 0 ? 0 : _edges[^1];

    /// <summary>Removes every column.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Clear() => _edges.Clear();

    /// <summary>Appends a column.</summary>
    /// <param name="width">Measured width.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(double width) => _edges.Add(Total + width);

    /// <summary>Gets a left edge.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The position.</returns>
    internal double Left(int column) => column == 0 ? 0 : _edges[column - 1];

    /// <summary>Gets a width.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The width.</returns>
    internal double Width(int column) => _edges[column] - Left(column);

    /// <summary>Finds the column at a position.</summary>
    /// <param name="position">Horizontal position relative to the first column.</param>
    /// <returns>The column, or <see cref="Count"/> beyond the last one.</returns>
    internal int At(double position)
    {
        var index = _edges.BinarySearch(position);
        return index < 0 ? ~index : index + 1;
    }

    /// <summary>Changes a width and moves the columns after it.</summary>
    /// <param name="column">Column.</param>
    /// <param name="width">Requested width.</param>
    internal void Resize(int column, double width)
    {
        var change = Math.Max(Minimum, width) - Width(column);
        for (var index = column; index < _edges.Count; index++)
        {
            _edges[index] += change;
        }
    }
}
