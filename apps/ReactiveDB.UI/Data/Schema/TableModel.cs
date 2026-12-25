// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The complete definition of a table or view, shared by the explorer, designer, diagrams, scripts and row editing.</summary>
/// <param name="Item">Catalog entry.</param>
/// <param name="Columns">Columns in order.</param>
/// <param name="Keys">Primary key first, then unique constraints.</param>
/// <param name="ForeignKeys">References to other tables.</param>
/// <param name="Checks">Row conditions.</param>
/// <param name="Indexes">Indexes other than those that enforce keys.</param>
internal sealed record TableModel(
    CatalogItem Item,
    IReadOnlyList<ColumnModel> Columns,
    IReadOnlyList<KeyModel> Keys,
    IReadOnlyList<ForeignKeyModel> ForeignKeys,
    IReadOnlyList<CheckModel> Checks,
    IReadOnlyList<IndexModel> Indexes)
{
    /// <summary>Gets the triggers.</summary>
    internal IReadOnlyList<TriggerModel> Triggers { get; init; } = [];

    /// <summary>Gets the SQL that recreates the relation, or null when it cannot be recovered.</summary>
    internal string? Definition { get; init; }

    /// <summary>Gets every other table that refers to this one, directly or through other tables. Changes to a referenced key include them.</summary>
    internal IReadOnlyList<TableModel> ReferencedBy { get; init; } = [];

    /// <summary>Gets the number of rows from the catalog, or null when the source does not know it.</summary>
    internal long? Rows { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Rows"/> is exact.</summary>
    internal bool IsExactCount { get; init; }

    /// <summary>Gets the storage size, or null when the source does not know it.</summary>
    internal long? Bytes { get; init; }

    /// <summary>Gets the comment, or null.</summary>
    internal string? Comment { get; init; }

    /// <summary>Gets why rows cannot be edited, or null when they can.</summary>
    internal string? ReadOnlyReason { get; init; }

    /// <summary>Gets the columns that identify a row: the primary key, otherwise a unique key without optional columns. Empty when there is none.</summary>
    internal IReadOnlyList<string> RowKey
    {
        get
        {
            foreach (var key in Keys)
            {
                if (Identifies(key))
                {
                    return key.Columns;
                }
            }

            return [];
        }
    }

    /// <summary>Finds a column by its exact name.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>The column, or null.</returns>
    internal ColumnModel? Column(string name)
    {
        foreach (var column in Columns)
        {
            if (column.Name == name)
            {
                return column;
            }
        }

        return null;
    }

    /// <summary>Gets the same definition as the database that holds it sees it, without the name under which it is attached.</summary>
    /// <returns>The definition for statements that run on the attached database itself.</returns>
    internal TableModel WithoutDatabase() => Item.Database is null ? this : this with { Item = Item with { Database = null } };

    /// <summary>Reports whether a key identifies every row.</summary>
    /// <param name="key">Primary key or unique constraint.</param>
    /// <returns>Whether it has no optional columns.</returns>
    private bool Identifies(KeyModel key) => key.IsPrimary || AreRequired(key.Columns);

    /// <summary>Reports whether every named column rejects missing values.</summary>
    /// <param name="names">Column names.</param>
    /// <returns>Whether all are required.</returns>
    private bool AreRequired(IReadOnlyList<string> names)
    {
        foreach (var name in names)
        {
            if (Column(name) is not { Required: true })
            {
                return false;
            }
        }

        return names.Count != 0;
    }
}
