// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Everything that differs between sources when rows are read.</summary>
/// <param name="Relation">Formats a table or view name.</param>
/// <param name="Column">Formats a column name.</param>
/// <param name="Literal">Formats a value for a declared type.</param>
/// <param name="Text">Converts a column to searchable text, or returns null for binary and similar columns.</param>
/// <param name="Paging">Limits the rows, given whether they are ordered, the rows to skip and the rows to return.</param>
internal sealed record SelectSyntax(
    Func<CatalogItem, string> Relation,
    Func<string, string> Column,
    Func<object?, string?, string> Literal,
    Func<ColumnModel, string?> Text,
    Func<bool, long, int, string> Paging)
{
    /// <summary>Gets the operator that matches text without regard to case.</summary>
    internal string Like { get; init; } = "LIKE";

    /// <summary>Gets the expression that counts rows.</summary>
    internal string Counter { get; init; } = "count(*)";

    /// <summary>Gets the characters that <see cref="Like"/> gives a meaning, including the escape character.</summary>
    internal string Wildcards { get; init; } = "%_!";

    /// <summary>Gets the function that finds the columns that need another expression and type before they can be compared or sorted.</summary>
    internal Func<ColumnModel, (string Expression, string? Type)?> Comparable { get; init; } = static _ => null;

    /// <summary>Gets the function that writes a column that the driver cannot read as it is, or returns null for every other column.</summary>
    internal Func<ColumnModel, string?> Shown { get; init; } = static _ => null;

    /// <summary>Gets the function that reports whether a column can be sorted.</summary>
    internal Func<ColumnModel, bool> IsOrderable { get; init; } = static _ => true;

    /// <summary>Gets the function that names the physical row address of a table without a key, or returns null.</summary>
    internal Func<TableModel, string?> Address { get; init; } = static _ => null;

    /// <summary>Gets the function that lists the order of pages when no sort is requested.</summary>
    internal Func<TableModel, IReadOnlyList<string>> PageOrder { get; init; } = static _ => [];

    /// <summary>Gets the function that selects the filters to apply first, because an index answers them only on their own.</summary>
    internal Func<TableQuery, IReadOnlyList<ColumnFilter>> Seek { get; init; } = static _ => [];
}
