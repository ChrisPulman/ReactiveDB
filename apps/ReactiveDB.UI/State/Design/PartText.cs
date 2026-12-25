// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Describes the parts of a table in plain words.</summary>
internal static class PartText
{
    /// <summary>Names of the parts with an explanation and the action that adds one.</summary>
    private static readonly (string Title, string Text, string Add)[] Parts =
    [
        ("Description", string.Empty, string.Empty),
        ("Columns", "The values that each row has.", "Add column"),
        ("Keys", "Columns that identify a row. Two rows cannot have the same values in them.", "Add key"),
        ("References", "Columns whose values must exist in another table.", "Add reference"),
        ("Checks", "Conditions that every row has to meet.", "Add check"),
        ("Indexes", "Make it faster to find and sort rows.", "Add index"),
        ("Triggers", "Statements that run when rows change.", "Add trigger"),
        ("Used by", "Tables that refer to this one.", string.Empty),
    ];

    /// <summary>Gets the name of a kind of part.</summary>
    /// <param name="part">Kind of part.</param>
    /// <returns>The heading.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Title(DesignPart part) => Parts[(int)part].Title;

    /// <summary>Gets the explanation of a kind of part.</summary>
    /// <param name="part">Kind of part.</param>
    /// <returns>One sentence.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Explain(DesignPart part) => Parts[(int)part].Text;

    /// <summary>Gets the action that adds a part.</summary>
    /// <param name="part">Kind of part.</param>
    /// <returns>Text of the button, or an empty text when nothing can be added.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Add(DesignPart part) => Parts[(int)part].Add;

    /// <summary>Reports whether a table can have a kind of part.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="part">Kind of part.</param>
    /// <returns>Whether the part is supported.</returns>
    internal static bool Supports(ISqlDialect dialect, CatalogItem table, DesignPart part) => part switch
    {
        DesignPart.Table => (dialect.Features & DialectFeatures.Comments) != 0,
        DesignPart.Triggers => (dialect.Features & DialectFeatures.Triggers) != 0,
        DesignPart.Indexes => !DesignAccess.IsAttached(dialect, table),
        _ => true,
    };

    /// <summary>Describes one part.</summary>
    /// <param name="design">Design.</param>
    /// <param name="line">Line of the part.</param>
    /// <returns>Main text and details.</returns>
    internal static (string Text, string Detail) Describe(TableDesign design, DesignLine line)
    {
        var table = design.Current;
        return line.Part switch
        {
            DesignPart.Keys => Key(table.Keys[line.Index]),
            DesignPart.References => Reference(table, table.ForeignKeys[line.Index]),
            DesignPart.Checks => (table.Checks[line.Index].Expression, table.Checks[line.Index].Name ?? string.Empty),
            DesignPart.Indexes => Index(table.Indexes[line.Index]),
            DesignPart.Triggers => (table.Triggers[line.Index].Name, table.Triggers[line.Index].Detail ?? string.Empty),
            DesignPart.ReferencedBy => ReferencedBy(design.Stored!, design.Stored!.ReferencedBy[line.Index]),
            _ => (string.Empty, string.Empty),
        };
    }

    /// <summary>Writes the name of a table, with its schema when that differs.</summary>
    /// <param name="item">Table.</param>
    /// <param name="schema">Schema that needs no mention.</param>
    /// <returns>The name.</returns>
    internal static string Name(CatalogItem item, string? schema) => item.Schema is { } other && other != schema ? $"{other}.{item.Name}" : item.Name;

    /// <summary>Writes the name of a column.</summary>
    /// <param name="name">Name, which is blank until someone types it.</param>
    /// <returns>The text.</returns>
    internal static string Column(string name) => string.IsNullOrWhiteSpace(name) ? "(no name yet)" : name;

    /// <summary>Describes what happens to values when the row that they refer to changes.</summary>
    /// <param name="action">Stored action.</param>
    /// <param name="cascade">Words for making the same change.</param>
    /// <returns>A few words, or null for the usual behavior.</returns>
    private static string? Action(string? action, string cascade) => action?.ToUpperInvariant() switch
    {
        "CASCADE" => cascade,
        "SET NULL" => "clear these values",
        "SET DEFAULT" => "use the default value",
        _ => null,
    };

    /// <summary>Describes a key.</summary>
    /// <param name="key">Key.</param>
    /// <returns>Main text and details.</returns>
    private static (string Text, string Detail) Key(KeyModel key) => (Columns(key.Columns), Join(key.IsPrimary ? "Primary key" : "Unique", key.Name));

    /// <summary>Describes a reference to another table.</summary>
    /// <param name="table">Table.</param>
    /// <param name="key">Reference.</param>
    /// <returns>Main text and details.</returns>
    private static (string Text, string Detail) Reference(TableModel table, ForeignKeyModel key)
    {
        var target = Name(key.Target, table.Item.Schema);
        var columns = key.TargetColumns.Count == 0 ? string.Empty : $" ({string.Join(", ", key.TargetColumns)})";
        var deletes = Action(key.OnDelete, "delete these rows too");
        var updates = Action(key.OnUpdate, "change these values too");
        return (
            $"{Columns(key.Columns)} → {target}{columns}",
            Join(deletes is null ? null : $"On delete: {deletes}", updates is null ? null : $"On change: {updates}", key.Name));
    }

    /// <summary>Describes an index.</summary>
    /// <param name="index">Index.</param>
    /// <returns>Main text and details.</returns>
    private static (string Text, string Detail) Index(IndexModel index)
    {
        var method = index.Method?.ToUpperInvariant() is null or "BTREE" ? null : index.Method;
        return (index.Name, Join(index.IsUnique ? "Unique" : null, Columns(IndexOrder.Read(index)), index.Filter is null ? null : $"only where {index.Filter}", method));
    }

    /// <summary>Describes how another table refers to this one.</summary>
    /// <param name="table">Table.</param>
    /// <param name="other">Other table.</param>
    /// <returns>Main text and details.</returns>
    private static (string Text, string Detail) ReferencedBy(TableModel table, TableModel other)
    {
        var columns = new List<string>();
        foreach (var key in other.ForeignKeys)
        {
            if (key.Target.Name == table.Item.Name && (key.Target.Schema is null || key.Target.Schema == table.Item.Schema))
            {
                columns.Add(Columns(key.Columns));
            }
        }

        return (Name(other.Item, table.Item.Schema), columns.Count == 0 ? "Through another table" : string.Join("; ", columns));
    }

    /// <summary>Lists columns.</summary>
    /// <param name="names">Names and expressions.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Columns(IReadOnlyList<string> names) => SqlList.Join(names, Column);

    /// <summary>Joins the texts that exist.</summary>
    /// <param name="texts">Texts.</param>
    /// <returns>One text.</returns>
    private static string Join(params ReadOnlySpan<string?> texts)
    {
        var result = new List<string>(texts.Length);
        foreach (var text in texts)
        {
            if (!string.IsNullOrEmpty(text))
            {
                result.Add(text);
            }
        }

        return string.Join(", ", result);
    }
}
