// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>One neutral change to a table. Only the parts that belong to its kind are present.</summary>
/// <param name="Kind">Change.</param>
/// <param name="Table">Requested definition of the table that changes.</param>
internal sealed record TableChange(TableChangeKind Kind, TableModel Table)
{
    /// <summary>Gets the stored table when it is renamed.</summary>
    internal CatalogItem? Stored { get; init; }

    /// <summary>Gets the stored name of a renamed column, constraint or index.</summary>
    internal string? Name { get; init; }

    /// <summary>Gets the stored column when it is changed or removed.</summary>
    internal ColumnModel? Before { get; init; }

    /// <summary>Gets the requested column.</summary>
    internal ColumnModel? Column { get; init; }

    /// <summary>Gets the key.</summary>
    internal KeyModel? Key { get; init; }

    /// <summary>Gets the reference.</summary>
    internal ForeignKeyModel? ForeignKey { get; init; }

    /// <summary>Gets the row condition.</summary>
    internal CheckModel? Check { get; init; }

    /// <summary>Gets the index.</summary>
    internal IndexModel? Index { get; init; }

    /// <summary>Gets a value indicating whether another table changes, because it refers to the edited one.</summary>
    internal bool IsElsewhere { get; init; }

    /// <summary>Gets the position at which the change was found.</summary>
    internal int Position { get; init; }

    /// <summary>Gets the column order before the columns are moved.</summary>
    internal IReadOnlyList<string> Order { get; init; } = [];
}
