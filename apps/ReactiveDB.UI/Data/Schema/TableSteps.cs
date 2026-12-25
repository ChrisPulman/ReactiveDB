// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Describes the changes of a table, whatever statement carries them out.</summary>
internal static class TableSteps
{
    /// <summary>Start of descriptions of new parts.</summary>
    private const string Add = "Add";

    /// <summary>Start of descriptions of removed parts.</summary>
    private const string Remove = "Remove";

    /// <summary>Creates the step of one change.</summary>
    /// <param name="change">Change.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="rewrites">Whether every row is copied or checked.</param>
    /// <returns>The step.</returns>
    internal static DesignStep Create(TableChange change, string sql, bool rewrites = false) =>
        new(sql, Describe(change) + Where(change), rewrites, change.Kind is TableChangeKind.DropColumn && LosesValues(change.Table, change.Before!));

    /// <summary>Names the table of a change when it is not the edited one.</summary>
    /// <param name="change">Change.</param>
    /// <returns>The end of the description, or an empty string.</returns>
    internal static string Where(TableChange change) => change.IsElsewhere ? $" in {change.Table.Item.Name}" : string.Empty;

    /// <summary>Describes all differences of a column that one statement changes.</summary>
    /// <param name="change">Column change.</param>
    /// <param name="hasNewType">Whether the type differs.</param>
    /// <returns>The description.</returns>
    internal static string Column(TableChange change, bool hasNewType)
    {
        var (before, column) = (change.Before!, change.Column!);
        var parts = new List<string>();
        if (hasNewType)
        {
            parts.Add(DesignText.Type(before, column));
        }

        if (before.Required != column.Required)
        {
            parts.Add(DesignText.Required(column));
        }

        if (before.Default != column.Default && !column.IsIdentity)
        {
            parts.Add(DesignText.Default(column));
        }

        if (before.IsIdentity != column.IsIdentity)
        {
            parts.Add(DesignText.Identity(column));
        }

        for (var index = 1; index < parts.Count; index++)
        {
            parts[index] = char.ToLowerInvariant(parts[index][0]) + parts[index][1..];
        }

        return (parts.Count == 0 ? DesignText.Column("Change column", column) : string.Join(SqlList.Comma, parts)) + Where(change);
    }

    /// <summary>Reports whether the values of a removed column are lost. Those of a computed one can be computed again.</summary>
    /// <param name="after">Requested definition.</param>
    /// <param name="column">Removed column.</param>
    /// <returns>Whether the column stores values of its own or becomes one that does.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool LosesValues(TableModel after, ColumnModel column) => column.Computed is null || after.Column(column.Name) is { Computed: null };

    /// <summary>Describes a change in plain words.</summary>
    /// <param name="change">Change.</param>
    /// <returns>The description.</returns>
    private static string Describe(TableChange change) => change.Kind switch
    {
        TableChangeKind.RenameTable => DesignText.Rename(change.Stored!, change.Table.Item),
        TableChangeKind.DropForeignKey => DesignText.ForeignKey(Remove, change.ForeignKey!),
        TableChangeKind.DropCheck => DesignText.Check(Remove, change.Check!),
        TableChangeKind.DropIndex => DesignText.Index(Remove, change.Index!),
        TableChangeKind.DropKey => DesignText.Key(Remove, change.Key!),
        TableChangeKind.DropColumn => DesignText.Column("Delete column", change.Before!),
        TableChangeKind.RenameColumn => DesignText.Rename("column", change.Name, change.Column!.Name),
        TableChangeKind.AddColumn => DesignText.Column("Add column", change.Column!),
        TableChangeKind.MoveColumns => "Change the order of the columns",
        TableChangeKind.RenameKey => DesignText.Rename("key", change.Name, change.Key!.Name),
        TableChangeKind.AddKey => DesignText.Key(Add, change.Key!),
        TableChangeKind.RenameCheck => DesignText.Rename("check", change.Name, change.Check!.Name),
        TableChangeKind.AddCheck => DesignText.Check(Add, change.Check!),
        TableChangeKind.RenameIndex => DesignText.Rename("index", change.Name, change.Index!.Name),
        TableChangeKind.AddIndex => DesignText.Index(Add, change.Index!),
        TableChangeKind.RenameForeignKey => DesignText.Rename("reference", change.Name, change.ForeignKey!.Name),
        TableChangeKind.AddForeignKey => DesignText.ForeignKey(Add, change.ForeignKey!),
        _ => DesignText.Column("Change column", change.Column!),
    };
}
