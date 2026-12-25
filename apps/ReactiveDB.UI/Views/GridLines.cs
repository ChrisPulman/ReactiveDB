// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ReactiveDB.UI.Views;

/// <summary>Keeps the laid out text of recently drawn cells.</summary>
/// <param name="font">Font of the cells.</param>
internal sealed class GridLines(GridFont font) : IDisposable
{
    /// <summary>Lines kept before the unused ones are released.</summary>
    private const int Limit = 4096;

    /// <summary>Width change that does not move any glyph.</summary>
    private const double Tolerance = 0.01;

    /// <summary>Lines by row and column.</summary>
    private readonly Dictionary<(int Row, int Column), (object? Value, double Width, GridLine Line, int Frame)> _lines = [];

    /// <summary>Number of the present frame.</summary>
    private int _frame;

    /// <summary>Gets the font.</summary>
    internal GridFont Font => font;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Clear();

    /// <summary>Gets the line of a cell, laying it out when its value or width changed.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column of the result.</param>
    /// <param name="value">Value to compare with the drawn one.</param>
    /// <param name="width">Available width, which must be finite.</param>
    /// <param name="format">Creates the text.</param>
    /// <returns>The line, owned by this cache.</returns>
    internal GridLine Get(int row, int column, object? value, double width, Func<int, object?, string> format)
    {
        ref var entry = ref CollectionsMarshal.GetValueRefOrAddDefault(_lines, (row, column), out var exists);
        if (exists && Math.Abs(entry.Width - width) < Tolerance && IsSame(entry.Value, value))
        {
            entry.Frame = _frame;
            return entry.Line;
        }

        entry.Line?.Dispose();
        entry = (value, width, font.Layout(format(column, value), width), _frame);
        return entry.Line;
    }

    /// <summary>Gets the line of a cell whose text never changes.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <returns>The line, or null when it must be created.</returns>
    internal GridLine? Find(int row, int column)
    {
        ref var entry = ref CollectionsMarshal.GetValueRefOrNullRef(_lines, (row, column));
        if (Unsafe.IsNullRef(ref entry))
        {
            return null;
        }

        entry.Frame = _frame;
        return entry.Line;
    }

    /// <summary>Ends a frame, and releases the lines that it did not use when there are many.</summary>
    internal void Trim()
    {
        var frame = _frame;
        _frame++;
        if (_lines.Count <= Limit)
        {
            return;
        }

        foreach (var (key, entry) in _lines)
        {
            if (entry.Frame == frame)
            {
                continue;
            }

            entry.Line.Dispose();
            _ = _lines.Remove(key);
        }
    }

    /// <summary>Releases every line.</summary>
    internal void Clear()
    {
        foreach (var (_, _, line, _) in _lines.Values)
        {
            line.Dispose();
        }

        _lines.Clear();
    }

    /// <summary>Compares values without reading collections, whose contents never change in place.</summary>
    /// <param name="left">Drawn value.</param>
    /// <param name="right">Present value.</param>
    /// <returns>Whether both have the same text.</returns>
    private static bool IsSame(object? left, object? right) => ReferenceEquals(left, right) || (left is ValueType or string && left.Equals(right));
}
