// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>A list about a source, such as its largest tables or its sessions.</summary>
/// <param name="Columns">Columns in display order.</param>
/// <param name="Rows">Original values in column order.</param>
internal sealed record AdminTable(IReadOnlyList<AdminColumn> Columns, object?[][] Rows)
{
    /// <summary>Most rows that a list keeps. The queries return the most important ones first.</summary>
    internal const int MaximumRows = 5_000;

    /// <summary>Gets a remark about the list, or null.</summary>
    internal string? Note { get; init; }

    /// <summary>Reads a list completely, up to <see cref="MaximumRows"/>.</summary>
    /// <param name="columns">Columns of the rows.</param>
    /// <param name="rows">Rows in column order.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The list, with a note when rows were left out.</returns>
    internal static async Task<AdminTable> ReadAsync(IReadOnlyList<AdminColumn> columns, IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken)
    {
        var read = new List<object?[]>();
        string? note = null;
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (read.Count == MaximumRows)
            {
                note = $"Only the first {MaximumRows:N0} rows are shown.";
                break;
            }

            read.Add(row);
        }

        return new(columns, [.. read]) { Note = note };
    }

    /// <summary>Finds a column.</summary>
    /// <param name="title">Title.</param>
    /// <returns>The position, or -1.</returns>
    internal int Position(string title)
    {
        for (var index = 0; index < Columns.Count; index++)
        {
            if (Columns[index].Title == title)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Finds the first row with a value.</summary>
    /// <param name="title">Column title.</param>
    /// <param name="text">Complete text of the value.</param>
    /// <returns>The row, or null.</returns>
    internal AdminRow? Find(string title, string text)
    {
        for (var index = 0; index < Rows.Length; index++)
        {
            if (Row(index) is { } row && row.Text(title) == text)
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>Reports whether a column holds numbers, which its first present value decides.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether it does.</returns>
    internal bool IsNumeric(int column)
    {
        if (Columns[column].Format is AdminFormat.YesNo)
        {
            return false;
        }

        foreach (var row in Rows)
        {
            if (column < row.Length && row[column] is { } value)
            {
                return CellText.IsNumeric(value);
            }
        }

        return false;
    }

    /// <summary>Adds a column.</summary>
    /// <param name="position">Place of the new column.</param>
    /// <param name="column">Column.</param>
    /// <param name="values">One value for each row.</param>
    /// <returns>The wider list.</returns>
    internal AdminTable Insert(int position, AdminColumn column, object?[] values)
    {
        List<AdminColumn> columns = [.. Columns];
        columns.Insert(position, column);
        var rows = new object?[Rows.Length][];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = [.. Rows[index][..position], values[index], .. Rows[index][position..]];
        }

        return this with { Columns = columns, Rows = rows };
    }

    /// <summary>Leaves out columns that have no value in any row, because the source does not know them.</summary>
    /// <param name="titles">Titles of columns that can be left out.</param>
    /// <returns>The same rows with fewer columns. An empty list keeps its columns.</returns>
    internal AdminTable WithoutEmpty(params ReadOnlySpan<string> titles)
    {
        var table = this;
        foreach (var title in titles)
        {
            var position = table.Position(title);
            if (Rows.Length == 0 || Array.Exists(table.Rows, row => row[position] is not (null or "")))
            {
                continue;
            }

            List<AdminColumn> columns = [.. table.Columns];
            columns.RemoveAt(position);
            table = table with { Columns = columns, Rows = Array.ConvertAll(table.Rows, row => (object?[])[.. row[..position], .. row[(position + 1)..]]) };
        }

        return table;
    }

    /// <summary>Gets a row with access by column title.</summary>
    /// <param name="index">Zero-based row.</param>
    /// <returns>The row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal AdminRow Row(int index) => new(this, Rows[index]);
}
