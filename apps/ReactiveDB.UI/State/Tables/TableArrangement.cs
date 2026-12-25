// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Tables;

/// <summary>How the rows of a table are filtered, ordered and arranged on the screen. Columns are named, so that it survives a change of the structure.</summary>
internal sealed record TableArrangement
{
    /// <summary>Largest table that is ordered by its key when the user chose no order. Larger ones appear as they are stored, because every page would sort them again.</summary>
    private const long KeyOrderedRows = 100_000;

    /// <summary>Gets the names of the columns in display order, including hidden ones. Columns that are not named follow.</summary>
    internal IReadOnlyList<string> Order { get; init; } = [];

    /// <summary>Gets the names of the hidden columns.</summary>
    internal IReadOnlySet<string> Hidden { get; init; } = FrozenSet<string>.Empty;

    /// <summary>Gets the name of the last column that stays at the left, or null.</summary>
    internal string? LastFrozen { get; init; }

    /// <summary>Gets the widths chosen by the user, by column name.</summary>
    internal IReadOnlyDictionary<string, double> Widths { get; init; } = FrozenDictionary<string, double>.Empty;

    /// <summary>Gets the conditions that must all hold.</summary>
    internal IReadOnlyList<FilterCondition> Filters { get; init; } = [];

    /// <summary>Gets the sort keys, most important first.</summary>
    internal IReadOnlyList<SortColumn> Sort { get; init; } = [];

    /// <summary>Gets the text searched in every column, or an empty string.</summary>
    internal string Find { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether one row is shown as a form.</summary>
    internal bool ShowsForm { get; init; }

    /// <summary>Gets a value indicating whether anything hides rows.</summary>
    internal bool IsFiltered => Filters.Count != 0 || Find.Length != 0;

    /// <summary>Reports whether another arrangement asks for the same rows in the same order. The columns and the form do not matter.</summary>
    /// <param name="other">Other arrangement.</param>
    /// <returns>Whether nothing has to be read again for it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool HasSameRows(TableArrangement other) => ReferenceEquals(Filters, other.Filters) && ReferenceEquals(Sort, other.Sort) && Find == other.Find;

    /// <summary>Orders the rows by one more column, or no longer by it.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="descending">Whether the largest value comes first, or null to leave the column out.</param>
    /// <param name="adds">Whether the present sort keys stay.</param>
    /// <returns>The arrangement with the other order. A column that was a sort key keeps its place.</returns>
    internal TableArrangement SortedBy(string name, bool? descending, bool adds)
    {
        var sort = new List<SortColumn>();
        var isPlaced = false;
        foreach (var key in Sort)
        {
            if (key.Column != name && adds)
            {
                sort.Add(key);
            }
            else if (key.Column == name && descending is { } order)
            {
                sort.Add(new(name, order));
                isPlaced = true;
            }
        }

        if (!isPlaced && descending is { } last)
        {
            sort.Add(new(name, last));
        }

        return this with { Sort = sort };
    }

    /// <summary>Lists the positions of the columns of a table in display order.</summary>
    /// <param name="table">Prepared table.</param>
    /// <returns>Every column that the interface shows exactly once, and the hidden ones among them. At least one is not hidden.</returns>
    internal (List<int> Order, HashSet<int> Hidden) Columns(TableModel table)
    {
        var count = RowIdentity.VisibleColumns(table);
        var positions = new Dictionary<string, int>(count, StringComparer.Ordinal);
        for (var column = 0; column < count; column++)
        {
            _ = positions.TryAdd(table.Columns[column].Name, column);
        }

        var order = new List<int>(count);
        var hidden = new HashSet<int>();
        var placed = new bool[count];
        foreach (var name in Order)
        {
            if (positions.TryGetValue(name, out var column) && !placed[column])
            {
                Place(column);
            }
        }

        for (var column = 0; column < count; column++)
        {
            if (!placed[column])
            {
                Place(column);
            }
        }

        if (hidden.Count == count)
        {
            hidden.Clear();
        }

        return (order, hidden);

        void Place(int column)
        {
            placed[column] = true;
            order.Add(column);
            if (Hidden.Contains(table.Columns[column].Name))
            {
                _ = hidden.Add(column);
            }
        }
    }

    /// <summary>Describes the rows to read. Conditions and sort keys of columns that no longer exist are left out.</summary>
    /// <param name="table">Prepared table.</param>
    /// <returns>The query.</returns>
    internal TableQuery Query(TableModel table)
    {
        var filters = new List<ColumnFilter>(Filters.Count);
        foreach (var condition in Filters)
        {
            if (table.Column(condition.Column.Name) is { } column)
            {
                filters.Add(condition.Filter with { Column = column });
            }
        }

        var sort = new List<SortColumn>(Sort.Count);
        foreach (var key in Sort)
        {
            if (table.Column(key.Column) is not null)
            {
                sort.Add(key);
            }
        }

        if (sort.Count == 0 && table.Rows <= KeyOrderedRows)
        {
            // Some sources store rows in the order of a hash, which looks like no order at all.
            sort.AddRange(SqlList.Map(table.RowKey, static name => new SortColumn(name, false)));
        }

        return new(table, filters, sort, Find.Length == 0 ? null : Find);
    }

    /// <summary>Describes a complete read of the rows with only the visible columns in display order.</summary>
    /// <param name="table">Prepared table.</param>
    /// <returns>The query.</returns>
    internal TableQuery ShownQuery(TableModel table)
    {
        var (order, hidden) = Columns(table);
        var shown = new List<ColumnModel>(order.Count);
        foreach (var column in order)
        {
            if (!hidden.Contains(column))
            {
                shown.Add(table.Columns[column]);
            }
        }

        return Query(table) with { Shown = shown };
    }
}
