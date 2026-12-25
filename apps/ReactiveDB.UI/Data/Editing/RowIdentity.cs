// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>
/// Decides how the rows of a table are recognized while they are edited. SQLite and PostgreSQL number the rows of tables without a key,
/// so that number is read as a trailing column that the interface does not show.
/// </summary>
internal static class RowIdentity
{
    /// <summary>Names under which SQLite offers the row number, unless a column uses the name.</summary>
    private static readonly string[] SqliteNames = ["rowid", "_rowid_", "oid"];

    /// <summary>Position of a row version in PostgreSQL, which no column can use as its name.</summary>
    private static readonly string[] PostgreSqlNames = ["ctid"];

    /// <summary>Prepares a table for reading and editing.</summary>
    /// <param name="table">Stored definition.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <returns>A table with a row key, or with the reason why its rows cannot be edited.</returns>
    internal static TableModel Prepare(TableModel table, ProviderDialect? provider)
    {
        if (table.ReadOnlyReason is not null)
        {
            return table;
        }

        if (Refusal(table.Item, provider) is { } refusal)
        {
            return table with { ReadOnlyReason = refusal };
        }

        if (table.RowKey.Count != 0)
        {
            return table;
        }

        foreach (var name in Candidates(provider))
        {
            if (!IsUsed(table, name))
            {
                return table with
                {
                    Columns = [.. table.Columns, new(name, string.Empty, true, null, false, name)],
                    Keys = [new(null, true, [name]), .. table.Keys],
                };
            }
        }

        return table with { ReadOnlyReason = "This table has no primary key, so its rows cannot be told apart. Add a primary key to edit them." };
    }

    /// <summary>Counts the columns that the interface shows.</summary>
    /// <param name="table">Prepared table.</param>
    /// <returns>The number of columns without the row number.</returns>
    internal static int VisibleColumns(TableModel table) => table.Columns is [.., { } last] && IsHidden(last) ? table.Columns.Count - 1 : table.Columns.Count;

    /// <summary>Reports whether a column only identifies the row.</summary>
    /// <param name="column">Column of a prepared table.</param>
    /// <returns>Whether the column is not part of the stored definition.</returns>
    internal static bool IsHidden(ColumnModel column) => column.Computed == column.Name;

    /// <summary>Explains why a relation cannot be edited at all.</summary>
    /// <param name="item">Catalog entry.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <returns>The reason, or null.</returns>
    private static string? Refusal(CatalogItem item, ProviderDialect? provider) => item switch
    {
        { Kind: not CatalogKind.Table } => "The rows of a view cannot be edited. Edit the tables that it reads.",
        { IsReadOnly: true } => "This database is open for reading only.",
        { Database: not null } when provider is null => "The rows of an attached database cannot be edited. Open its file as a source of its own.",
        _ => null,
    };

    /// <summary>Lists the names of the row number.</summary>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <returns>Names in order of preference.</returns>
    private static string[] Candidates(ProviderDialect? provider)
    {
        if (ReferenceEquals(provider, ProviderDialect.Sqlite))
        {
            return SqliteNames;
        }

        return ReferenceEquals(provider, ProviderDialect.PostgreSql) ? PostgreSqlNames : [];
    }

    /// <summary>Reports whether a column has a name, ignoring case as SQLite does.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Name.</param>
    /// <returns>Whether the name is taken.</returns>
    private static bool IsUsed(TableModel table, string name)
    {
        foreach (var column in table.Columns)
        {
            if (column.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
