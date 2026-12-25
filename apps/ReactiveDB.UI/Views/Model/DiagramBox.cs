// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Model;

/// <summary>A table in a diagram.</summary>
internal sealed class DiagramBox
{
    /// <summary>Row reported for the table name.</summary>
    internal const int TitleRow = -1;

    /// <summary>Height of the table name.</summary>
    internal const double TitleHeight = 28;

    /// <summary>Height of a column.</summary>
    internal const double RowHeight = 20;

    /// <summary>Space beside text.</summary>
    internal const double Padding = 10;

    /// <summary>Space for the key mark of a column.</summary>
    internal const double MarkWidth = 18;

    /// <summary>Space below the last column.</summary>
    private const double BottomPadding = 5;

    /// <summary>Space between the name and the type of a column.</summary>
    private const double TypeGap = 14;

    /// <summary>Narrowest box.</summary>
    private const double MinimumWidth = 120;

    /// <summary>Widest box.</summary>
    private const double MaximumWidth = 340;

    /// <summary>Most columns that a box lists.</summary>
    private const int MaximumRows = 24;

    /// <summary>Size of the box.</summary>
    private readonly Size _size;

    /// <summary>Initializes a new instance of the <see cref="DiagramBox"/> class.</summary>
    /// <param name="table">Position in the graph.</param>
    /// <param name="model">Definition.</param>
    /// <param name="title">Displayed name.</param>
    /// <param name="keysOnly">Whether only columns that belong to keys and references are listed.</param>
    /// <param name="fonts">Fonts to measure with.</param>
    internal DiagramBox(int table, TableModel model, string title, bool keysOnly, DiagramFonts fonts)
    {
        Table = table;
        Model = model;
        Title = title;
        Columns = Select(model, keysOnly);
        var hidden = model.Columns.Count - Columns.Count;
        More = hidden == 0 ? null : StatusText.Count(hidden, "more column");
        var width = fonts.Title.Estimate(title) + Padding + Padding;
        foreach (var column in Columns)
        {
            width = Math.Max(width, MarkWidth + fonts.Text.Estimate(column.Name) + TypeGap + fonts.Text.Estimate(column.Detail ?? string.Empty) + Padding + Padding);
        }

        width = Math.Max(width, More is null ? 0 : MarkWidth + fonts.Text.Estimate(More) + Padding + Padding);
        var rows = Columns.Count + (More is null ? 0 : 1);
        _size = new(Math.Ceiling(Math.Clamp(width, MinimumWidth, MaximumWidth)), TitleHeight + (rows * RowHeight) + (rows == 0 ? 0 : BottomPadding));
    }

    /// <summary>Gets the position in the graph.</summary>
    internal int Table { get; }

    /// <summary>Gets the definition.</summary>
    internal TableModel Model { get; }

    /// <summary>Gets the displayed name.</summary>
    internal string Title { get; }

    /// <summary>Gets the listed columns with their types and key marks.</summary>
    internal IReadOnlyList<CatalogItem> Columns { get; }

    /// <summary>Gets the text that counts the other columns, or null when all are listed.</summary>
    internal string? More { get; }

    /// <summary>Gets or sets the top left corner.</summary>
    internal Point Position { get; set; }

    /// <summary>Gets the place in the diagram.</summary>
    internal Rect Bounds => new(Position, _size);

    /// <summary>Copies the box with its present place.</summary>
    /// <returns>The copy.</returns>
    internal DiagramBox Copy() => (DiagramBox)MemberwiseClone();

    /// <summary>Gets the place of a column.</summary>
    /// <param name="row">Row, or <see cref="TitleRow"/>.</param>
    /// <returns>The place in the diagram.</returns>
    internal Rect RowBounds(int row) => row < 0
        ? new(Position, new Size(_size.Width, TitleHeight))
        : new(Position.X, Position.Y + TitleHeight + (row * RowHeight), _size.Width, RowHeight);

    /// <summary>Gets the height at which a line meets a column.</summary>
    /// <param name="column">Column name.</param>
    /// <returns>Center of its row, or of the table name when the column is not listed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal double Anchor(string column) => RowBounds(RowOf(column)).Center.Y;

    /// <summary>Finds the row of a column.</summary>
    /// <param name="column">Column name.</param>
    /// <returns>The row, or <see cref="TitleRow"/>.</returns>
    internal int RowOf(string column)
    {
        for (var row = 0; row < Columns.Count; row++)
        {
            if (Columns[row].Name.Equals(column, StringComparison.OrdinalIgnoreCase))
            {
                return row;
            }
        }

        return TitleRow;
    }

    /// <summary>Finds the row at a height.</summary>
    /// <param name="point">Point inside the box.</param>
    /// <returns>The row of a column, or <see cref="TitleRow"/> for every other place.</returns>
    internal int RowAt(Point point)
    {
        var row = (int)Math.Floor((point.Y - Position.Y - TitleHeight) / RowHeight);
        return row >= 0 && row < Columns.Count ? row : TitleRow;
    }

    /// <summary>Selects the listed columns.</summary>
    /// <param name="model">Definition.</param>
    /// <param name="keysOnly">Whether only columns that belong to keys and references are listed.</param>
    /// <returns>Columns in the order of the table.</returns>
    private static List<CatalogItem> Select(TableModel model, bool keysOnly)
    {
        const ColumnTraits marked = ColumnTraits.PrimaryKey | ColumnTraits.Unique | ColumnTraits.ForeignKey;
        var all = new List<CatalogItem>(model.Columns.Count);
        var keys = 0;
        foreach (var column in model.Columns)
        {
            var item = CatalogEntries.Column(model, column);
            all.Add(item);
            keys += (item.Traits & marked) != 0 ? 1 : 0;
        }

        if (!keysOnly && all.Count <= MaximumRows)
        {
            return all;
        }

        // Columns with relations are always listed, because lines end at them.
        var others = keysOnly ? 0 : Math.Max(0, MaximumRows - keys);
        var result = new List<CatalogItem>(keys + others);
        foreach (var item in all)
        {
            var isKey = (item.Traits & marked) != 0;
            if (!isKey && others == 0)
            {
                continue;
            }

            others -= isKey ? 0 : 1;
            result.Add(item);
        }

        return result;
    }
}
