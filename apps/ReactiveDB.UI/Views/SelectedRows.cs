// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Views;

/// <summary>Rows that are selected in a result. When a repeated query or another order puts other rows in their places, the selection follows them.</summary>
/// <remarks>
/// Otherwise the user would copy the values of another row by mistake.
/// A result has no key, so a row is recognized by all of its values. When they have changed, the first column names the row,
/// provided that no other row has the same value there, and that no other column leads to another row.
/// </remarks>
internal sealed class SelectedRows
{
    /// <summary>Most rows before and after the earlier place that are compared. A repeated query never has more.</summary>
    private const int Reach = QueryView.MaximumLiveRows;

    /// <summary>Rows as they were shown.</summary>
    private readonly IRowSource _source;

    /// <summary>Rows in the order of the query.</summary>
    private readonly ResultPages _rows;

    /// <summary>Selected cells.</summary>
    private readonly GridRange _range;

    /// <summary>Place of the row where the selection began, in the order of the query.</summary>
    private readonly int _anchor;

    /// <summary>Place of the current row in the order of the query.</summary>
    private readonly int _row;

    /// <summary>Whether the first column can name a row. A calculated number, such as a count, does not.</summary>
    private readonly bool _isNamed;

    /// <summary>Whether several rows are selected, and these are all rows.</summary>
    private readonly bool _isAll;

    /// <summary>Whether nothing was selected any more.</summary>
    private readonly bool _isReleased;

    /// <summary>Initializes a new instance of the <see cref="SelectedRows"/> class.</summary>
    /// <param name="grid">Grid.</param>
    /// <param name="source">Rows as they are shown.</param>
    /// <param name="rows">Rows in the order of the query.</param>
    /// <param name="sql">Query.</param>
    private SelectedRows(ResultGrid grid, IRowSource source, ResultPages rows, string sql)
    {
        (_source, _rows, _range, _isReleased, _isNamed) = (source, rows, grid.Range, grid.IsReleased, StartsWithColumn(sql));
        (_anchor, _row) = (Stored(source, _range.AnchorRow), Stored(source, _range.Row));
        _isAll = _range.Top == 0 && _range.Bottom != 0 && _range.Bottom == source.Count - 1;
    }

    /// <summary>Remembers the selected rows of a result, before other rows are shown.</summary>
    /// <param name="grid">Grid.</param>
    /// <param name="sql">Query that is repeated.</param>
    /// <returns>The rows, or null when there are none.</returns>
    internal static SelectedRows? Of(ResultGrid grid, string sql) =>
        grid.Source is { } source && Unsorted(source) is { } rows && grid.Range.Bottom < source.Count ? new(grid, source, rows, sql) : null;

    /// <summary>Selects the same rows again, or nothing when the current one is gone. Its rows must not be released yet.</summary>
    /// <param name="grid">Grid that shows other rows with the same columns.</param>
    internal void Return(ResultGrid grid)
    {
        if (grid.Source is not { } source || Unsorted(source) is not { } rows)
        {
            return;
        }

        if (!_isReleased && _isAll)
        {
            grid.Follow(0, source.Count - 1);
            return;
        }

        var (anchor, row) = Find(source, rows);
        if (row < 0)
        {
            grid.Release();
            return;
        }

        grid.Follow(anchor, row);
    }

    /// <summary>Reports whether the first column of a query is one of its source, and not a calculated value.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Whether the query starts with a column, or with all of them.</returns>
    private static bool StartsWithColumn(string sql)
    {
        const string separator = ",";
        var words = new SqlWords(sql, separator[0]);
        if (!words.MoveNext() || !words.Current.Equals("SELECT", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var start = words.Start;
        while (words.MoveNext())
        {
            if (words.Current.SequenceEqual(separator) || words.Current.Equals("FROM", StringComparison.OrdinalIgnoreCase))
            {
                return !sql.AsSpan(start, words.Start - start).Contains('(');
            }
        }

        return false;
    }

    /// <summary>Gets the rows of a source in the order of the query.</summary>
    /// <param name="source">Displayed rows.</param>
    /// <returns>The rows, or null for another kind of source.</returns>
    private static ResultPages? Unsorted(IRowSource source) => source is SortedRows sorted ? sorted.Rows : source as ResultPages;

    /// <summary>Finds the place of a displayed row in the order of the query.</summary>
    /// <param name="source">Displayed rows.</param>
    /// <param name="index">Displayed row.</param>
    /// <returns>Its place.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Stored(IRowSource source, int index) => source is SortedRows sorted ? sorted.PlaceOf(index) : index;

    /// <summary>Finds the displayed place of a row.</summary>
    /// <param name="source">Displayed rows.</param>
    /// <param name="place">Place in the order of the query.</param>
    /// <returns>Displayed row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Shown(IRowSource source, int place) => source is SortedRows sorted ? sorted.IndexOf(place) : place;

    /// <summary>Reads displayed rows that follow each other.</summary>
    /// <param name="source">Displayed rows.</param>
    /// <param name="rows">Rows in the order of the query.</param>
    /// <param name="top">First displayed row.</param>
    /// <param name="bottom">Last displayed row.</param>
    /// <returns>Their values.</returns>
    private static object?[][] Read(IRowSource source, ResultPages rows, int top, int bottom)
    {
        if (source is not SortedRows)
        {
            return [.. rows.Scan(top, bottom + 1)];
        }

        object?[][] stored = [.. rows.Scan(0, rows.Count)];
        var values = new object?[bottom - top + 1][];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = stored[Stored(source, top + index)];
        }

        return values;
    }

    /// <summary>Reads one row.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="place">Existing place.</param>
    /// <returns>Its values.</returns>
    private static object?[] Read(ResultPages rows, int place)
    {
        object?[] values = [];
        foreach (var row in rows.Scan(place, place + 1))
        {
            values = row;
        }

        return values;
    }

    /// <summary>Compares two rows.</summary>
    /// <param name="left">First row.</param>
    /// <param name="right">Second row.</param>
    /// <returns>Whether all values have the same content.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsSame(object?[] left, object?[] right) => ValueComparer.SameRow(left, right, Math.Max(left.Length, right.Length));

    /// <summary>Finds for each column the only row with a value.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="values">Value of each column.</param>
    /// <returns>The places. One is negative when no row or several rows have the value, or when it is missing.</returns>
    private static int[] FindOnly(ResultPages rows, object?[] values)
    {
        const int none = -1;
        const int several = -2;
        var found = new int[values.Length];
        Array.Fill(found, none);
        var place = 0;
        foreach (var row in rows.Scan(0, rows.Count))
        {
            for (var column = 0; column < values.Length; column++)
            {
                if (values[column] is { } value && ValueComparer.Same(ValueComparer.At(row, column), value))
                {
                    found[column] = found[column] == none ? place : several;
                }
            }

            place++;
        }

        return found;
    }

    /// <summary>Finds a changed row by the value of its first column.</summary>
    /// <param name="before">Rows of the earlier result.</param>
    /// <param name="after">Rows of the later result.</param>
    /// <param name="values">Earlier values of the row.</param>
    /// <returns>Its present place, or -1 when it is not certain.</returns>
    private static int FindNamed(ResultPages before, ResultPages after, object?[] values)
    {
        if (values.Length == 0 || before.Count > Reach || after.Count > Reach)
        {
            return -1;
        }

        var (earlier, later) = (FindOnly(before, values), FindOnly(after, values));
        if (earlier[0] < 0 || later[0] < 0)
        {
            return -1;
        }

        for (var column = 1; column < values.Length; column++)
        {
            // Another row can have got the first value of this one, such as a price.
            if (earlier[column] >= 0 && later[column] >= 0 && later[column] != later[0])
            {
                return -1;
            }
        }

        return later[0];
    }

    /// <summary>Finds the row with the same values that is nearest to a place.</summary>
    /// <param name="rows">Rows in the order of the query.</param>
    /// <param name="values">Values.</param>
    /// <param name="place">Earlier place of the row.</param>
    /// <returns>Its present place, or -1 when there is none.</returns>
    private static int FindNearest(ResultPages rows, object?[] values, int place)
    {
        var index = Math.Max(0, Math.Min(place, rows.Count) - Reach);
        var nearest = -1;
        foreach (var row in rows.Scan(index, Math.Min(rows.Count, place + Reach)))
        {
            if (index > place && nearest >= 0 && index - place >= place - nearest)
            {
                break;
            }

            nearest = IsSame(row, values) ? index : nearest;
            index++;
        }

        return nearest;
    }

    /// <summary>Finds the current row and the one where the selection began. Rows that came between the selected ones are not selected with them.</summary>
    /// <param name="source">Displayed rows.</param>
    /// <param name="rows">Rows in the order of the query.</param>
    /// <returns>Their displayed places. Both are the current row when the selected rows are not together any more, and negative when it is gone.</returns>
    private (int Anchor, int Row) Find(IRowSource source, ResultPages rows)
    {
        try
        {
            var stored = _isReleased ? -1 : FindPlace(rows, _row);
            if (stored < 0)
            {
                return (stored, stored);
            }

            var row = Shown(source, stored);
            var first = _anchor == _row ? stored : FindPlace(rows, _anchor);
            var anchor = first < 0 ? row : Shown(source, first);
            return anchor - row == _range.AnchorRow - _range.Row && AreTogether(source, rows, row - _range.Row) ? (anchor, row) : (row, row);
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        {
            // Rows that cannot be read cannot be compared either.
            return (-1, -1);
        }
    }

    /// <summary>Tells whether the rows between both ends of the selection are still the same ones.</summary>
    /// <param name="source">Displayed rows.</param>
    /// <param name="rows">Rows in the order of the query.</param>
    /// <param name="shift">Number of rows by which both ends have moved.</param>
    /// <returns>Whether no other row came between them.</returns>
    private bool AreTogether(IRowSource source, ResultPages rows, int shift)
    {
        if (_range.Bottom - _range.Top <= 1)
        {
            return true;
        }

        if (_rows.Count > Reach || rows.Count > Reach)
        {
            return false;
        }

        var (before, after) = (Read(_source, _rows, _range.Top, _range.Bottom), Read(source, rows, _range.Top + shift, _range.Bottom + shift));
        for (var index = 0; index < before.Length; index++)
        {
            var hasName = _isNamed && before[index] is [{ } name, ..] && ValueComparer.Same(ValueComparer.At(after[index], 0), name);
            if (!hasName && !IsSame(before[index], after[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Finds a row among other ones.</summary>
    /// <param name="rows">Rows in the order of the query.</param>
    /// <param name="place">Earlier place of the row.</param>
    /// <returns>Its present place, or -1 when it is gone.</returns>
    private int FindPlace(ResultPages rows, int place)
    {
        // The same rows can be shown in another order.
        if (ReferenceEquals(rows, _rows))
        {
            return place;
        }

        var values = Read(_rows, place);
        if (place < rows.Count && IsSame(Read(rows, place), values))
        {
            return place;
        }

        if (FindNearest(rows, values, place) is var nearest and >= 0)
        {
            return nearest;
        }

        // The only row of a total stays the same one when its values change.
        if (_rows.Count == 1 && rows.Count == 1)
        {
            return 0;
        }

        return _isNamed ? FindNamed(_rows, rows, values) : -1;
    }
}
