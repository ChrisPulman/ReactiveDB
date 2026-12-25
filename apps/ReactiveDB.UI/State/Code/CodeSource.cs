// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Code;

/// <summary>A table, view, subquery or common table expression whose columns a statement can use.</summary>
/// <param name="Name">Name with which its columns are qualified: the alias, or the name without its schema.</param>
/// <param name="Table">Definition in the catalog, or null for a query.</param>
/// <param name="Columns">Columns with their types.</param>
/// <param name="Start">First place at which the columns are visible.</param>
internal sealed record CodeSource(string Name, TableModel? Table, IReadOnlyList<ColumnModel> Columns, int Start)
{
    /// <summary>Gets the end of the part of the statement in which the columns are visible.</summary>
    internal int End { get; init; } = int.MaxValue;

    /// <summary>Gets the place at which the source is named.</summary>
    internal int Place { get; init; }

    /// <summary>Gets the place of the word by which the statement calls it, such as its short name.</summary>
    internal int NamedAt { get; init; } = -1;

    /// <summary>Gets the end of its name, after which a short name can follow, or -1 where none is possible.</summary>
    internal int NameEnd { get; init; } = -1;

    /// <summary>Gets the name as the statement writes it, with its quotes, or an empty text for a data file without a short name.</summary>
    internal string Written { get; init; } = Name;

    /// <summary>Gets a value indicating whether only its name is known, because it is defined before the query that uses it.</summary>
    internal bool IsDefinition { get; init; }

    /// <summary>Reports whether its columns can be used at a place.</summary>
    /// <param name="offset">Place in the statement.</param>
    /// <returns>Whether the source is visible there.</returns>
    internal bool IsVisible(int offset) => !IsDefinition && Start <= offset && End >= offset;
}
