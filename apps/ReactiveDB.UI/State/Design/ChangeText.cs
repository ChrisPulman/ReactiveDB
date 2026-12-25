// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Describes the differences between two definitions of a table in plain words.</summary>
internal static class ChangeText
{
    /// <summary>Text for a missing value.</summary>
    private const string None = "none";

    /// <summary>Describes a difference.</summary>
    /// <param name="change">Change that removes the difference.</param>
    /// <returns>The description.</returns>
    internal static string Describe(TableChange change) => change.Kind switch
    {
        TableChangeKind.DropColumn => $"Remove column {change.Before!.Name}, {Type(change.Before)}",
        TableChangeKind.RenameColumn => $"Rename column {change.Name} to {change.Column!.Name}",
        TableChangeKind.AddColumn => $"Add column {change.Column!.Name}, {Type(change.Column)}{(change.Column.Required ? ", required" : null)}",
        TableChangeKind.ChangeColumn => $"Change column {change.Column!.Name}: {Compare(change.Before!, change.Column)}",
        TableChangeKind.MoveColumns => "Change the order of the columns",
        TableChangeKind.DropKey => $"Remove the {Key(change.Key!)}",
        TableChangeKind.AddKey => $"Add the {Key(change.Key!)}",
        TableChangeKind.DropForeignKey => $"Remove the reference {Reference(change.ForeignKey!)}",
        TableChangeKind.AddForeignKey => $"Add the reference {Reference(change.ForeignKey!)}",
        TableChangeKind.DropCheck => $"Remove the check {change.Check!.Expression}",
        TableChangeKind.AddCheck => $"Add the check {change.Check!.Expression}",
        TableChangeKind.DropIndex => $"Remove the {Index(change.Index!)}",
        TableChangeKind.AddIndex => $"Add the {Index(change.Index!)}",
        TableChangeKind.RenameTable => $"Rename the table to {change.Table.Item.Name}",
        _ => $"Rename {change.Name} to {change.Key?.Name ?? change.ForeignKey?.Name ?? change.Check?.Name ?? change.Index?.Name}",
    };

    /// <summary>Lists what differs between two columns.</summary>
    /// <param name="before">Stored column.</param>
    /// <param name="after">Requested column.</param>
    /// <returns>The description.</returns>
    private static string Compare(ColumnModel before, ColumnModel after)
    {
        var parts = new List<string>();
        if (!before.Type.Equals(after.Type, StringComparison.OrdinalIgnoreCase))
        {
            parts.Add($"{Type(before)} becomes {Type(after)}");
        }

        if (before.Required != after.Required)
        {
            parts.Add(after.Required ? "requires a value" : "allows missing values");
        }

        if (before.IsIdentity != after.IsIdentity)
        {
            parts.Add(after.IsIdentity ? "numbers new rows" : "no longer numbers new rows");
        }

        AddValue(parts, "default", before.Default, after.Default);
        AddValue(parts, "calculation", before.Computed, after.Computed);
        return parts.Count == 0 ? "write it again" : string.Join(SqlList.Comma, parts);
    }

    /// <summary>Adds a value that differs.</summary>
    /// <param name="parts">Destination.</param>
    /// <param name="name">Name of the value.</param>
    /// <param name="before">Stored value, or null.</param>
    /// <param name="after">Requested value, or null.</param>
    private static void AddValue(List<string> parts, string name, string? before, string? after)
    {
        if (before != after)
        {
            parts.Add($"{name} {before ?? None} becomes {after ?? None}");
        }
    }

    /// <summary>Writes the type of a column.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The type.</returns>
    private static string Type(ColumnModel column) => column.Type.Length == 0 ? "any type" : column.Type;

    /// <summary>Describes a key.</summary>
    /// <param name="key">Key.</param>
    /// <returns>The description.</returns>
    private static string Key(KeyModel key) => $"{(key.IsPrimary ? "primary" : "unique")} key on {string.Join(SqlList.Comma, key.Columns)}";

    /// <summary>Describes a reference.</summary>
    /// <param name="key">Reference.</param>
    /// <returns>The description.</returns>
    private static string Reference(ForeignKeyModel key)
    {
        var actions = new List<string>();
        AddAction(actions, "delete", key.OnDelete);
        AddAction(actions, "change", key.OnUpdate);
        return $"from {string.Join(SqlList.Comma, key.Columns)} to {key.Target.Name}{(actions.Count == 0 ? null : $" ({string.Join(SqlList.Comma, actions)})")}";
    }

    /// <summary>Adds what a reference does.</summary>
    /// <param name="actions">Destination.</param>
    /// <param name="when">What happens to the other row.</param>
    /// <param name="action">Action, or null.</param>
    private static void AddAction(List<string> actions, string when, string? action)
    {
        if (action?.ToUpperInvariant() is { } name and not ("NO ACTION" or "RESTRICT"))
        {
            actions.Add($"on {when} {name.ToLowerInvariant()}");
        }
    }

    /// <summary>Describes an index.</summary>
    /// <param name="index">Index.</param>
    /// <returns>The description.</returns>
    private static string Index(IndexModel index) =>
        $"{(index.IsUnique ? "unique " : null)}index {index.Name} on {string.Join(SqlList.Comma, index.Parts)}{(index.Filter is null ? null : $" where {index.Filter}")}";
}
