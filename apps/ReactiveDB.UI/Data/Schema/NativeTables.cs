// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates and changes the tables and views of the ReactiveDB engine.</summary>
internal static class NativeTables
{
    /// <summary>Product name in messages.</summary>
    private const string Source = "ReactiveDB";

    /// <summary>Suffix of the conditions by which the catalog reports required columns.</summary>
    private const string RequirementSuffix = "_not_null";

    /// <summary>Defaults without quotes.</summary>
    private static readonly string[] Constants = ["NULL", "TRUE", "FALSE", "null", "true", "false"];

    /// <summary>Writes the common parts of a definition.</summary>
    private static readonly TableText Text = new(NativeNames.Declared, NativeNames.Relation) { NamesChecks = false, Restricts = false };

    /// <summary>Gets the comparison rules of the engine.</summary>
    internal static DiffRules Rules { get; } = new(Source, StringComparer.OrdinalIgnoreCase, NativeNames.Column, NativeNames.Relation, NativeTypes.Same)
    {
        KeyOwnsRequirement = true,
        MovesColumns = true,
        Refers = NativeTypes.Refers,
        DefaultMethod = string.Empty,
        IsGenerated = NativeNames.IsGenerated,
    };

    /// <summary>Writes a schema name.</summary>
    /// <param name="schema">Schema.</param>
    /// <returns>The SQL name.</returns>
    internal static string Schema(CatalogItem schema) => schema.Database is { } database
        ? $"{NativeNames.Declared(database)}.{NativeNames.Declared(schema.Name)}"
        : NativeNames.Declared(schema.Name);

    /// <summary>Creates a view.</summary>
    /// <param name="view">Definition.</param>
    /// <param name="verb">CREATE, optionally with OR REPLACE.</param>
    /// <returns>The step.</returns>
    internal static DesignStep CreateView(TableModel view, string verb = "CREATE")
    {
        _ = NativeNames.Declared(view.Item.Name);
        return new($"{verb} VIEW {NativeNames.Relation(view.Item)}{ViewText.Parse(view.Definition).Body}", $"{(verb is "CREATE" ? "Create" : "Change")} view {view.Item.Name}");
    }

    /// <summary>Changes a view.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> AlterView(TableModel before, TableModel after)
    {
        var steps = new List<DesignStep>();
        if (NativeNames.Relation(before.Item) != NativeNames.Relation(after.Item))
        {
            _ = NativeNames.Declared(after.Item.Name);
            steps.Add(new($"ALTER VIEW {NativeNames.Relation(before.Item)} RENAME TO {NativeNames.Relation(after.Item)}", DesignText.Rename(before.Item, after.Item)));
        }

        if (before.Definition != after.Definition)
        {
            steps.Add(CreateView(after, "CREATE OR REPLACE"));
        }

        return steps;
    }

    /// <summary>Creates an index.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Index.</param>
    /// <returns>The step.</returns>
    internal static DesignStep CreateIndex(TableModel table, IndexModel index)
    {
        Require.That(table.Item.Database is null, $"Open {table.Item.Database} on its own to add indexes to its tables.");
        var unique = index.IsUnique ? "UNIQUE " : string.Empty;
        return new(
            $"CREATE {unique}INDEX {NativeNames.Declared(index.Name)} ON {NativeNames.Relation(table.Item)} {NativeIndex.Write(table, index)}",
            DesignText.Index("Add", index),
            true);
    }

    /// <summary>Adds a reference.</summary>
    /// <param name="table">Table.</param>
    /// <param name="key">Reference.</param>
    /// <returns>The step.</returns>
    internal static DesignStep AddForeignKey(TableModel table, ForeignKeyModel key) =>
        new($"{Alter(table.Item)} ADD {Text.ForeignKey(key)}", DesignText.ForeignKey("Add", key), true);

    /// <summary>Writes one change that the engine makes in place, or describes it for a rebuild.</summary>
    /// <param name="change">Change.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Render(TableChange change)
    {
        var table = change.Table;
        var alter = Alter(table.Item);
        return change.Kind switch
        {
            TableChangeKind.RenameTable => [TableSteps.Create(change, $"{Alter(change.Stored!)} RENAME TO {NativeNames.Relation(table.Item)}")],
            TableChangeKind.DropForeignKey or TableChangeKind.DropCheck or TableChangeKind.MoveColumns => [TableSteps.Create(change, string.Empty, true)],
            TableChangeKind.DropIndex => [TableSteps.Create(change, $"DROP INDEX {change.Index!.Name}")],
            TableChangeKind.DropKey => [TableSteps.Create(change, $"{alter} DROP CONSTRAINT {change.Key!.Name}", true)],
            TableChangeKind.DropColumn => [TableSteps.Create(change, $"{alter} DROP COLUMN {change.Before!.Name}", true)],
            TableChangeKind.RenameColumn => [TableSteps.Create(change, $"{alter} RENAME COLUMN {change.Name} TO {NativeNames.Declared(change.Column!.Name)}")],
            TableChangeKind.ChangeColumn => ChangeColumn(alter, change.Before!, change.Column!),
            TableChangeKind.AddColumn => [TableSteps.Create(change, $"{alter} ADD COLUMN {Column(change.Column!)}", true)],
            TableChangeKind.AddKey => [TableSteps.Create(change, $"{alter} ADD {Text.Key(Named(change.Key!, table.Item.Name, UsedNames(table)))}", true)],
            TableChangeKind.AddCheck => [TableSteps.Create(change, $"{alter} ADD {Text.Check(change.Check!)}", true)],
            TableChangeKind.AddIndex => [CreateIndex(table, change.Index!)],
            TableChangeKind.AddForeignKey => [AddForeignKey(table, change.ForeignKey!)],
            _ => [],
        };
    }

    /// <summary>Creates a table and its indexes.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Create(TableModel table)
    {
        var model = Standard(table);
        TableChecks.Validate(model, Rules.Names);
        var steps = new List<DesignStep> { new(CreateTable(model), $"Create table {model.Item.Name}") };
        foreach (var index in model.Indexes)
        {
            steps.Add(CreateIndex(model, index));
        }

        return steps;
    }

    /// <summary>Compares two definitions of a table.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>What differs.</returns>
    internal static TableDiff Compare(TableModel before, TableModel after) => new(Standard(before), Standard(after), Rules);

    /// <summary>Changes a table.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Alter(TableModel before, TableModel after)
    {
        foreach (var column in before.Columns)
        {
            _ = Require.Text(column.Type, $"{before.Item.Name} was created by a program and can only be changed there.");
        }

        var stored = Standard(before);
        var diff = Compare(stored, after);
        diff.RequireDefaults(before.Rows);
        foreach (var column in after.Columns)
        {
            // An index that uses a wrong name would otherwise be named as the cause.
            if (before.Column(column.Name) is null)
            {
                _ = NativeNames.Declared(column.Name);
            }
        }

        foreach (var index in diff.After.Indexes)
        {
            // The engine rejects a type that breaks an index only after earlier steps have run.
            NativeIndex.Check(diff.After, index);
        }

        if (NeedsRebuild(stored, diff))
        {
            return new NativeRebuild(stored, diff).Write();
        }

        var steps = new List<DesignStep>();
        foreach (var change in diff.Changes)
        {
            steps.AddRange(Render(change));
        }

        return steps;
    }

    /// <summary>Writes the statement that creates a table. Every key gets a name, because the engine can remove only named keys.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The statement.</returns>
    internal static string CreateTable(TableModel table)
    {
        _ = NativeNames.Declared(table.Item.Name);
        return Text.Create(table.Item, SqlList.Map(table.Columns, Column), NamedKeys(table), table.Checks, table.ForeignKeys);
    }

    /// <summary>Starts a statement that changes a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The start of the statement.</returns>
    private static string Alter(CatalogItem table) => $"ALTER TABLE {NativeNames.Relation(table)}";

    /// <summary>Writes a column definition.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The clause.</returns>
    private static string Column(ColumnModel column)
    {
        var name = NativeNames.Declared(column.Name);
        Require.That(string.IsNullOrWhiteSpace(column.Computed), $"{Source} has no computed columns. Remove the expression of {name}, or compute it in a view.");
        return $"{name} {NativeTypes.Declared(column.Type)}{(column.Required ? " NOT NULL" : string.Empty)}{(Default(column) is { } value ? $" DEFAULT {value}" : string.Empty)}";
    }

    /// <summary>Reads and checks a default.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The value, or null when there is none.</returns>
    private static string? Default(ColumnModel column)
    {
        var value = column.Default?.Trim() ?? string.Empty;
        Require.That(
            value.Length != 0 || !column.IsIdentity,
            $"{Source} has no identity columns. Create a sequence and enter nextval('sequence') as the default of {column.Name}.");
        Require.That(
            value.Length == 0 || IsNumber(value) || IsFixed(value),
            $"The default of {column.Name} must be a number, a text in single quotes, TRUE, FALSE, a list such as [1, 2] or nextval('sequence').");
        return value.Length == 0 ? null : value;
    }

    /// <summary>Recognizes the other defaults that the engine accepts.</summary>
    /// <param name="value">Default.</param>
    /// <returns>Whether it is one text, one list, one constant or a sequence.</returns>
    private static bool IsFixed(string value)
    {
        var tokens = new SqlTokens(value);
        _ = tokens.MoveNext();
        var isWhole = tokens.End == value.Length;
        return tokens.Kind switch
        {
            SqlTokenKind.Text => isWhole,
            SqlTokenKind.Name => isWhole && value[0] is '[',
            _ => Array.Exists(Constants, value.Equals) || tokens.Is("nextval"),
        };
    }

    /// <summary>Recognizes a plain number.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Whether it has only a sign, digits and one decimal point between digits.</returns>
    private static bool IsNumber(string text)
    {
        var digits = text.AsSpan(text[0] is '-' or '+' ? 1 : 0);
        var point = digits.IndexOf('.');
        return point < 0 ? IsDigits(digits) : IsDigits(digits[..point]) && IsDigits(digits[(point + 1)..]);
    }

    /// <summary>Recognizes digits.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Whether there is at least one digit and nothing else.</returns>
    private static bool IsDigits(ReadOnlySpan<char> text) => !text.IsEmpty && !text.ContainsAnyExceptInRange('0', '9');

    /// <summary>Changes the type, requirement and default of a column.</summary>
    /// <param name="alter">Start of the statement.</param>
    /// <param name="before">Stored column.</param>
    /// <param name="column">Requested column.</param>
    /// <returns>Ordered steps.</returns>
    private static List<DesignStep> ChangeColumn(string alter, ColumnModel before, ColumnModel column)
    {
        var steps = new List<DesignStep>();
        var change = $"{alter} ALTER COLUMN {NativeNames.Declared(column.Name)}";
        var value = Default(column);
        var isRetyped = !NativeTypes.Same(before.Type, column.Type);
        var hasNewDefault = value != before.Default?.Trim();
        var removesDefault = hasNewDefault && before.Default is not null;
        if (removesDefault && (isRetyped || value is null))
        {
            steps.Add(new($"{change} DROP DEFAULT", DesignText.Default(column with { Default = null })));
        }

        if (isRetyped)
        {
            steps.Add(new($"{change} TYPE {NativeTypes.Declared(column.Type)}", DesignText.Type(before, column), true, NativeTypes.Loses(before.Type, column.Type)));
        }

        if (hasNewDefault && value is not null)
        {
            steps.Add(new($"{change} SET DEFAULT {value}", DesignText.Default(column)));
        }

        if (column.Required != before.Required)
        {
            steps.Add(TableText.Requirement(change, column));
        }

        return steps;
    }

    /// <summary>Gives every key of a table a name.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>Named keys.</returns>
    private static KeyModel[] NamedKeys(TableModel table)
    {
        var used = UsedNames(table);
        return SqlList.Map(table.Keys, key => Named(key, table.Item.Name, used));
    }

    /// <summary>Gives a key a name.</summary>
    /// <param name="key">Key.</param>
    /// <param name="table">Table name.</param>
    /// <param name="used">Names in use.</param>
    /// <returns>The key itself, or a named copy.</returns>
    private static KeyModel Named(KeyModel key, string table, HashSet<string> used) =>
        IsNamed(key, table) ? key : key with { Name = NativeNames.Key(key, table, used) };

    /// <summary>Reports whether a key has a name that statements accept.</summary>
    /// <param name="key">Key.</param>
    /// <param name="table">Table name.</param>
    /// <returns>Whether it was named when it was created.</returns>
    private static bool IsNamed(KeyModel key, string table) => !string.IsNullOrEmpty(key.Name) && !NativeNames.IsGenerated(key.Name, table);

    /// <summary>Collects the names of keys.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>Names in use.</returns>
    private static HashSet<string> UsedNames(TableModel table)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in table.Keys)
        {
            if (IsNamed(key, table.Item.Name))
            {
                _ = used.Add(key.Name!);
            }
        }

        return used;
    }

    /// <summary>Removes the names and conditions that the catalog generates, and spells indexes as it does.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The definition as it was written.</returns>
    private static TableModel Standard(TableModel table)
    {
        var checks = new List<CheckModel>(table.Checks.Count);
        foreach (var check in table.Checks)
        {
            if (check.Name?.EndsWith(RequirementSuffix, StringComparison.Ordinal) != true)
            {
                checks.Add(check with { Name = null });
            }
        }

        return table with
        {
            Checks = checks,
            ForeignKeys = SqlList.Map(table.ForeignKeys, static key => key with { Name = null }),
            Indexes = SqlList.Map(table.Indexes, index => NativeIndex.Standard(table, index)),
            ReferencedBy = SqlList.Map(table.ReferencedBy, Standard),
        };
    }

    /// <summary>Reports whether the engine can make the changes only by copying the table.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="diff">Changes.</param>
    /// <returns>Whether a rebuild is needed.</returns>
    private static bool NeedsRebuild(TableModel before, TableDiff diff)
    {
        foreach (var change in diff.Changes)
        {
            var needs = change.Kind switch
            {
                TableChangeKind.DropForeignKey or TableChangeKind.DropCheck or TableChangeKind.MoveColumns => true,
                TableChangeKind.DropKey => !IsNamed(change.Key!, before.Item.Name) || IsReferenced(before, change.Key!.Columns),
                TableChangeKind.ChangeColumn => !ChangesInPlace(before, diff, change),
                _ => false,
            };
            if (needs)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether the engine can change a column in place.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="diff">Changes.</param>
    /// <param name="change">Column change.</param>
    /// <returns>Whether the type stays, or no reference uses the column.</returns>
    private static bool ChangesInPlace(TableModel before, TableDiff diff, TableChange change)
    {
        var column = change.Column!;
        return NativeTypes.Same(change.Before!.Type, column.Type)
            || (NativeTypes.ChangesInPlace(column.Type) && !Refers(diff.After, column.Name) && !IsReferenced(before, [column.Original!]));
    }

    /// <summary>Reports whether a column refers to another table.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Whether a reference uses it.</returns>
    private static bool Refers(TableModel table, string column)
    {
        foreach (var key in table.ForeignKeys)
        {
            if (SqlList.Contains(key.Columns, column, Rules.Names))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a reference points at one of several columns of a table.</summary>
    /// <param name="table">Stored definition.</param>
    /// <param name="columns">Stored column names.</param>
    /// <returns>Whether one is referenced.</returns>
    private static bool IsReferenced(TableModel table, IReadOnlyList<string> columns)
    {
        var name = NativeNames.Relation(table.Item);
        foreach (var other in (TableModel[])[table, .. table.ReferencedBy])
        {
            foreach (var key in other.ForeignKeys)
            {
                if (NativeNames.Relation(key.Target) == name && new HashSet<string>(key.TargetColumns, Rules.Names).Overlaps(columns))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
