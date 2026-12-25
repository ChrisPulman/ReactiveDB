// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Describes schema changes in plain words.</summary>
internal static class DesignText
{
    /// <summary>Longest condition repeated in a description.</summary>
    private const int MaximumLength = 60;

    /// <summary>Describes a change to a column.</summary>
    /// <param name="action">What happens to it.</param>
    /// <param name="column">Column.</param>
    /// <returns>The description.</returns>
    internal static string Column(string action, ColumnModel column) => $"{action} {column.Name}";

    /// <summary>Describes a new type.</summary>
    /// <param name="before">Stored column.</param>
    /// <param name="column">Requested column.</param>
    /// <returns>The description.</returns>
    internal static string Type(ColumnModel before, ColumnModel column) => $"Change the type of {column.Name} from {before.Type} to {column.Type}";

    /// <summary>Describes a new requirement.</summary>
    /// <param name="column">Requested column.</param>
    /// <returns>The description.</returns>
    internal static string Required(ColumnModel column) => column.Required ? $"Require a value in {column.Name}" : $"Allow missing values in {column.Name}";

    /// <summary>Describes a new default.</summary>
    /// <param name="column">Requested column.</param>
    /// <returns>The description.</returns>
    internal static string Default(ColumnModel column) => column.Default is { } value ? $"Set the default of {column.Name} to {value}" : $"Remove the default of {column.Name}";

    /// <summary>Describes a new way to fill a column.</summary>
    /// <param name="column">Requested column.</param>
    /// <returns>The description.</returns>
    internal static string Identity(ColumnModel column) => column.IsIdentity ? $"Number new rows in {column.Name}" : $"Stop numbering new rows in {column.Name}";

    /// <summary>Describes another name or schema.</summary>
    /// <param name="before">Stored entry.</param>
    /// <param name="after">Requested entry.</param>
    /// <returns>The description.</returns>
    internal static string Rename(CatalogItem before, CatalogItem after) => before.Name == after.Name
        ? $"Move {Kind(after)} {before.Name} to schema {after.Schema}"
        : $"Rename {Kind(after)} {before.Name} to {after.Name}";

    /// <summary>Describes another name.</summary>
    /// <param name="kind">What is renamed.</param>
    /// <param name="before">Stored name.</param>
    /// <param name="after">Requested name.</param>
    /// <returns>The description.</returns>
    internal static string Rename(string kind, string? before, string? after) => $"Rename {kind} {before} to {after}";

    /// <summary>Describes a key.</summary>
    /// <param name="action">What happens to it.</param>
    /// <param name="key">Key.</param>
    /// <returns>The description.</returns>
    internal static string Key(string action, KeyModel key) => $"{action} the {(key.IsPrimary ? "primary" : "unique")} key on {string.Join(SqlList.Comma, key.Columns)}";

    /// <summary>Describes a reference.</summary>
    /// <param name="action">What happens to it.</param>
    /// <param name="key">Reference.</param>
    /// <returns>The description.</returns>
    internal static string ForeignKey(string action, ForeignKeyModel key) => $"{action} the reference from {string.Join(SqlList.Comma, key.Columns)} to {key.Target.Name}";

    /// <summary>Describes a row condition.</summary>
    /// <param name="action">What happens to it.</param>
    /// <param name="check">Condition.</param>
    /// <returns>The description.</returns>
    internal static string Check(string action, CheckModel check) =>
        $"{action} the check {(check.Expression.Length > MaximumLength ? string.Concat(check.Expression.AsSpan(0, MaximumLength), "…") : check.Expression)}";

    /// <summary>Describes an index.</summary>
    /// <param name="action">What happens to it.</param>
    /// <param name="index">Index.</param>
    /// <returns>The description.</returns>
    internal static string Index(string action, IndexModel index) => $"{action} index {index.Name} on {string.Join(SqlList.Comma, index.Parts)}";

    /// <summary>Describes the removal of an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The description.</returns>
    internal static string Drop(CatalogItem item) => item.Kind switch
    {
        CatalogKind.Table => $"Delete table {item.Name} and all of its rows",
        CatalogKind.Schema or CatalogKind.Database => $"Delete {Kind(item)} {item.Name} and everything in it",
        CatalogKind.Column => $"Delete column {item.Name} and its values from {item.Owner}",
        CatalogKind.Key or CatalogKind.ForeignKey or CatalogKind.Check => $"Delete {Kind(item)} {item.Name} from {item.Owner}",
        _ => $"Delete {Kind(item)} {item.Name}",
    };

    /// <summary>Names a kind of entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The kind in lower case.</returns>
    internal static string Kind(CatalogItem item) => item.Kind switch
    {
        CatalogKind.ForeignKey => "reference",
        CatalogKind.Routine when IsProcedure(item) => "procedure",
        CatalogKind.Routine => "function",
        _ => item.Kind.ToString().ToLowerInvariant(),
    };

    /// <summary>Reports whether a routine is called as a statement instead of inside expressions.</summary>
    /// <param name="item">Routine.</param>
    /// <returns>Whether it is a procedure.</returns>
    internal static bool IsProcedure(CatalogItem item) => item.Detail?.Contains("procedure", StringComparison.OrdinalIgnoreCase) == true;
}
