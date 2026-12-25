// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.State.Admin;

/// <summary>The visible rows of an administration list after filtering and sorting.</summary>
internal sealed class AdminRows
{
    /// <summary>Rows before filtering and sorting.</summary>
    private AdminTable _table = new([], []);

    /// <summary>Text that a visible row contains.</summary>
    private string _filter = string.Empty;

    /// <summary>Gets the sorted column, or null for the order of the source.</summary>
    internal (int Column, bool Descending)? Sort { get; private set; }

    /// <summary>Gets the visible rows.</summary>
    internal IReadOnlyList<AdminRow> Visible { get; private set; } = [];

    /// <summary>Gets the number of rows without a filter.</summary>
    internal int Total => _table.Rows.Length;

    /// <summary>Gets the remark of the source about the list, or null.</summary>
    internal string? Note => _table.Note;

    /// <summary>Gets the column titles.</summary>
    internal string[] Titles
    {
        get
        {
            var titles = new string[_table.Columns.Count];
            for (var index = 0; index < titles.Length; index++)
            {
                titles[index] = _table.Columns[index].Title;
            }

            return titles;
        }
    }

    /// <summary>Replaces the rows. A sorted column stays sorted when it still exists.</summary>
    /// <param name="table">New rows.</param>
    internal void Replace(AdminTable table)
    {
        if (Sort is { } sort)
        {
            var position = sort.Column < _table.Columns.Count ? table.Position(_table.Columns[sort.Column].Title) : -1;
            Sort = position < 0 ? null : (position, sort.Descending);
        }

        _table = table;
        Arrange();
    }

    /// <summary>Shows only rows that contain a text.</summary>
    /// <param name="text">Text, or an empty string for all rows.</param>
    internal void Filter(string text)
    {
        _filter = text.Trim();
        Arrange();
    }

    /// <summary>Sorts by a column: first descending for numbers and ascending for text, then the other way, then not at all.</summary>
    /// <param name="column">Column.</param>
    internal void SortBy(int column)
    {
        var isDescending = _table.IsNumeric(column);
        if (Sort is not { } sort || sort.Column != column)
        {
            Sort = (column, isDescending);
        }
        else
        {
            Sort = sort.Descending == isDescending ? (column, !isDescending) : null;
        }

        Arrange();
    }

    /// <summary>Creates the cells that a grid shows.</summary>
    /// <returns>Rows in display order.</returns>
    internal object?[][] Cells()
    {
        var cells = new object?[Visible.Count][];
        for (var row = 0; row < cells.Length; row++)
        {
            var values = Visible[row].Values;
            var shown = new object?[_table.Columns.Count];
            for (var column = 0; column < shown.Length; column++)
            {
                shown[column] = AdminText.Display(column < values.Length ? values[column] : null, _table.Columns[column].Format);
            }

            cells[row] = shown;
        }

        return cells;
    }

    /// <summary>Writes a number that says how many of something exist.</summary>
    /// <param name="column">Column.</param>
    /// <param name="value">Value.</param>
    /// <returns>Text with separators for thousands, or null for other values.</returns>
    internal string? Write(int column, object? value) =>
        column < _table.Columns.Count && _table.Columns[column].Format is AdminFormat.Text && CellText.IsNumeric(value) ? AdminText.Format(value, AdminFormat.Text) : null;

    /// <summary>
    /// Finds the row that describes the same thing as a row of an earlier list.
    /// Several rows can, such as the locks of one session. Then an equal row is the same one, else the one at the same place among them.
    /// </summary>
    /// <param name="row">Earlier row.</param>
    /// <param name="keys">Number of leading columns that identify a row.</param>
    /// <returns>The visible position, or -1.</returns>
    internal int Find(AdminRow row, int keys)
    {
        var places = Places(_table, row, keys);
        var place = Places(row.Table, row, keys).GetValueOrDefault(row.Values);
        var (found, isEqual, distance) = (-1, false, int.MaxValue);
        for (var index = 0; index < Visible.Count; index++)
        {
            var values = Visible[index].Values;
            if (!places.TryGetValue(values, out var other))
            {
                continue;
            }

            var isSame = values.Length == row.Values.Length && IsSame(values, row.Values, values.Length);
            var away = Math.Abs(other - place);
            if (isSame == isEqual ? away < distance : isSame)
            {
                (found, isEqual, distance) = (index, isSame, away);
            }
        }

        return found;
    }

    /// <summary>Numbers the rows of a list that describe the same thing as another row.</summary>
    /// <param name="table">List in the order of the source.</param>
    /// <param name="row">Row.</param>
    /// <param name="keys">Number of leading columns that identify a row.</param>
    /// <returns>The place of each of these rows among them.</returns>
    private static Dictionary<object?[], int> Places(AdminTable table, AdminRow row, int keys)
    {
        var places = new Dictionary<object?[], int>(ReferenceEqualityComparer.Instance);
        foreach (var values in table.Rows)
        {
            if (IsSame(values, row.Values, keys))
            {
                places[values] = places.Count;
            }
        }

        return places;
    }

    /// <summary>Compares the identity of two rows.</summary>
    /// <param name="left">First row.</param>
    /// <param name="right">Second row.</param>
    /// <param name="keys">Number of leading columns that identify a row.</param>
    /// <returns>Whether they describe the same thing.</returns>
    private static bool IsSame(object?[] left, object?[] right, int keys)
    {
        for (var index = 0; index < keys; index++)
        {
            if (index >= left.Length || index >= right.Length || AdminText.Compare(left[index], right[index]) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Sorts rows. Rows with equal values keep the order of the source.</summary>
    /// <param name="rows">Rows in the order of the source.</param>
    /// <param name="column">Sorted column.</param>
    /// <param name="descending">Whether the largest value comes first.</param>
    private static void Order(List<AdminRow> rows, int column, bool descending)
    {
        var keyed = new (object? Value, int Place, AdminRow Row)[rows.Count];
        for (var index = 0; index < keyed.Length; index++)
        {
            var values = rows[index].Values;
            keyed[index] = (column < values.Length ? values[column] : null, index, rows[index]);
        }

        var direction = descending ? -1 : 1;
        Array.Sort(keyed, (left, right) => AdminText.Compare(left.Value, right.Value) is not 0 and var order ? direction * order : left.Place.CompareTo(right.Place));
        for (var index = 0; index < keyed.Length; index++)
        {
            rows[index] = keyed[index].Row;
        }
    }

    /// <summary>Applies the filter and the sort order.</summary>
    private void Arrange()
    {
        var rows = new List<AdminRow>(_table.Rows.Length);
        for (var index = 0; index < _table.Rows.Length; index++)
        {
            var row = _table.Row(index);
            if (_filter.Length == 0 || Contains(row))
            {
                rows.Add(row);
            }
        }

        if (Sort is { } sort)
        {
            Order(rows, sort.Column, sort.Descending);
        }

        Visible = rows;
    }

    /// <summary>Searches a row for the filter.</summary>
    /// <param name="row">Row.</param>
    /// <returns>Whether a shown value contains it.</returns>
    private bool Contains(AdminRow row)
    {
        for (var column = 0; column < Math.Min(row.Values.Length, _table.Columns.Count); column++)
        {
            if (AdminText.Format(row.Values[column], _table.Columns[column].Format).Contains(_filter, StringComparison.CurrentCultureIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
