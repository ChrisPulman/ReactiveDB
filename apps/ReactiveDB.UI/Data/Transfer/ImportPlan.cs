// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Everything that an import needs to know.</summary>
/// <param name="Rows">Rows to read.</param>
/// <param name="Columns">Destination of every source column.</param>
/// <param name="Session">Destination source.</param>
/// <param name="Item">Destination table.</param>
/// <param name="Mode">Treatment of the destination.</param>
/// <param name="Culture">How dates and numbers are written in text.</param>
internal sealed record ImportPlan(
    RawRows Rows,
    IReadOnlyList<ImportColumn> Columns,
    IDataSession Session,
    CatalogItem Item,
    ImportMode Mode,
    CultureInfo Culture)
{
    /// <summary>Gets the definition of an existing destination, or null for a new table.</summary>
    internal TableModel? Table { get; init; }

    /// <summary>Gets the definition of a new table with more than columns and a primary key, or null.</summary>
    internal TableModel? Definition { get; init; }

    /// <summary>Gets a value indicating whether a new table receives the keys and indexes of its source.</summary>
    internal bool KeepsKeys { get; init; }

    /// <summary>Gets a value indicating whether rows with a problem are left out instead of stopping the import.</summary>
    internal bool SkipsErrors { get; init; }

    /// <summary>Gets what the user can do when a row does not fit.</summary>
    internal string Advice { get; init; } = "Nothing was imported. Change the type of the column, or leave out rows with errors.";

    /// <summary>Gets the imported columns in source order.</summary>
    internal ImportColumn[] Included => Array.FindAll([.. Columns], static column => column.IsIncluded && column.Name.Length != 0);

    /// <summary>Gets the names of the key columns.</summary>
    internal string[] Key => Array.ConvertAll(Array.FindAll(Included, static column => column.IsKey), static column => column.Name);

    /// <summary>Finds the first reason why the import cannot start.</summary>
    /// <returns>Explanation, or null.</returns>
    internal string? Problem()
    {
        var included = Included;
        if (included.Length == 0)
        {
            return "Select at least one column.";
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in included)
        {
            if (!used.Add(column.Name))
            {
                return $"Two columns are stored in '{column.Name}'. Change or clear one of them.";
            }

            if (Table is null && Problem(column) is { } reason)
            {
                return reason;
            }
        }

        return Mode is ImportMode.Update or ImportMode.AddNew && Key.Length == 0 ? "Mark the columns that identify a row as key." : Missing(used);
    }

    /// <summary>Checks a column of a new table.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Explanation, or null.</returns>
    private string? Problem(ImportColumn column)
    {
        if (string.IsNullOrWhiteSpace(column.Type))
        {
            return $"Choose a type for '{column.Name}'.";
        }

        return Session is ProviderSession || NativeNames.CanDeclare(column.Name)
            ? null
            : $"'{column.Name}' cannot be the name of a column. Use letters, digits and underscores, and start with a letter.";
    }

    /// <summary>Finds a column of the destination that needs a value but receives none.</summary>
    /// <param name="used">Destination columns with a source.</param>
    /// <returns>Explanation, or null.</returns>
    private string? Missing(HashSet<string> used)
    {
        foreach (var column in Table?.Columns ?? [])
        {
            var isFilled = !column.Required || column.IsIdentity || column.Default is not null || !string.IsNullOrEmpty(column.Computed);
            if (!isFilled && !used.Contains(column.Name))
            {
                return $"The column '{column.Name}' needs a value. Choose the source column for it.";
            }
        }

        return null;
    }
}
