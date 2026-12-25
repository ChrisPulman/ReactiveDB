// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates and changes SQLite tables, in place where SQLite can do it and with a copy of the rows otherwise.</summary>
internal static class SqliteTables
{
    /// <summary>Product name in messages.</summary>
    private const string Source = "SQLite";

    /// <summary>Schema of the opened file.</summary>
    private const string Main = "main";

    /// <summary>Start of the index names that SQLite creates for keys.</summary>
    private const string GeneratedKey = "sqlite_autoindex_";

    /// <summary>Start of the names by which the catalog reports references, before their number.</summary>
    private const string GeneratedReference = "fk";

    /// <summary>Gets the name syntax.</summary>
    internal static SqlNames Names { get; } = new('"', '"');

    /// <summary>Gets the comparison rules.</summary>
    internal static DiffRules Rules { get; } = new(
        Source,
        StringComparer.OrdinalIgnoreCase,
        Names.Name,
        static item => $"{(string.IsNullOrEmpty(item.Schema) ? Main : item.Schema)}.{item.Name}".ToUpperInvariant(),
        SqliteColumns.Same) { RequiresKeyColumns = false, MovesColumns = true, KeepsComputed = true, IsGenerated = static (name, _) => IsGenerated(name) };

    /// <summary>Gets the writer of the common parts of a definition.</summary>
    private static TableText Text { get; } = new(Names.Name, Names.Relation) { Target = static item => Names.Name(item.Name) };

    /// <summary>Creates a table and its indexes.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Create(TableModel table)
    {
        var model = Standard(table);
        TableChecks.Validate(model, Rules.Names);
        var steps = new List<DesignStep> { new(CreateTable(model, model.Item, new(table.Definition)), $"Create table {model.Item.Name}") };
        foreach (var index in model.Indexes)
        {
            steps.Add(new(CreateIndex(model, index), DesignText.Index("Add", index)));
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
        var stored = Standard(before);
        var definition = new SqlDefinition(before.Definition);
        Require.That(definition.Count("VIRTUAL") == 0 || definition.Count("TABLE") == 0 || !IsVirtual(before.Definition!), $"{before.Item.Name} is managed by an extension and cannot be changed.");
        var diff = Compare(stored, after);
        diff.RequireDefaults(before.Rows);
        Require.That(
            string.Equals(before.Item.Schema ?? Main, after.Item.Schema ?? Main, StringComparison.OrdinalIgnoreCase),
            $"{Source} cannot move a table to another file.");
        if (NeedsRebuild(diff, definition))
        {
            return new SqliteRebuild(stored, diff, definition).Write();
        }

        var steps = new List<DesignStep>();
        foreach (var change in diff.Changes)
        {
            steps.AddRange(Render(change, definition));
        }

        return steps;
    }

    /// <summary>Writes the statement that creates a table.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="item">Name of the new table.</param>
    /// <param name="stored">Attributes and options to keep.</param>
    /// <returns>The statement.</returns>
    internal static string CreateTable(TableModel table, CatalogItem item, SqlDefinition stored)
    {
        var identity = SqliteColumns.Identity(table);
        var keys = new List<KeyModel>(table.Keys);
        _ = identity is not null && keys.Remove(identity);
        foreach (var key in table.ForeignKeys)
        {
            Require.That(
                string.Equals(key.Target.Schema ?? Main, table.Item.Schema ?? Main, StringComparison.OrdinalIgnoreCase),
                $"{Source} cannot refer to {key.Target.Name}, because it is in another file.");
        }

        var columns = SqlList.Map(table.Columns, column => SqliteColumns.Write(column, stored, Names, column.IsIdentity ? identity : null));
        var options = (stored.HasOption("ROWID"), stored.HasOption("STRICT")) switch
        {
            (true, true) => " WITHOUT ROWID, STRICT",
            (true, false) => " WITHOUT ROWID",
            (false, true) => " STRICT",
            _ => string.Empty,
        };
        return Text.Create(item, columns, keys, table.Checks, table.ForeignKeys) + options;
    }

    /// <summary>Writes the statement that creates an index.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Index.</param>
    /// <returns>The statement.</returns>
    internal static string CreateIndex(TableModel table, IndexModel index)
    {
        Require.That(
            string.IsNullOrWhiteSpace(index.Method) || index.Method.Equals(Rules.DefaultMethod, StringComparison.OrdinalIgnoreCase),
            $"{Source} has only one kind of index. Remove the method of {index.Name}.");
        var filter = string.IsNullOrWhiteSpace(index.Filter) ? string.Empty : $" WHERE {index.Filter.Trim()}";
        var parts = Text.Parts(index, table, static expression => expression);
        return $"CREATE {(index.IsUnique ? "UNIQUE " : string.Empty)}INDEX {Names.Member(table.Item, index.Name)} ON {Names.Name(table.Item.Name)} ({parts}){filter}";
    }

    /// <summary>Renames a table. Names that differ only in case need a name in between.</summary>
    /// <param name="stored">Stored entry.</param>
    /// <param name="requested">Requested entry.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Rename(CatalogItem stored, CatalogItem requested)
    {
        var summary = DesignText.Rename(stored, requested);
        if (!stored.Name.Equals(requested.Name, StringComparison.OrdinalIgnoreCase))
        {
            return [new($"{Alter(stored)} RENAME TO {Names.Name(requested.Name)}", summary)];
        }

        var between = stored with { Name = $"{stored.Name}_renaming" };
        return [new($"{Alter(stored)} RENAME TO {Names.Name(between.Name)}", DesignText.Rename(stored, between)), new($"{Alter(between)} RENAME TO {Names.Name(requested.Name)}", summary)];
    }

    /// <summary>Renames a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="before">Stored name.</param>
    /// <param name="after">Requested name.</param>
    /// <returns>The step.</returns>
    internal static DesignStep RenameColumn(CatalogItem table, string before, string after) =>
        new($"{Alter(table)} RENAME COLUMN {Names.Name(before)} TO {Names.Name(after)}", DesignText.Rename("column", before, after));

    /// <summary>Starts a statement that changes a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The start of the statement.</returns>
    private static string Alter(CatalogItem table) => $"ALTER TABLE {Names.Relation(table)}";

    /// <summary>Writes one change that SQLite makes in place.</summary>
    /// <param name="change">Change.</param>
    /// <param name="stored">Attributes of the stored columns.</param>
    /// <returns>Ordered steps.</returns>
    private static IReadOnlyList<DesignStep> Render(TableChange change, SqlDefinition stored)
    {
        var table = change.Table;
        var alter = Alter(table.Item);
        return change.Kind switch
        {
            TableChangeKind.RenameTable => Rename(change.Stored!, table.Item),
            TableChangeKind.DropCheck => [TableSteps.Create(change, $"{alter} DROP CONSTRAINT {Names.Name(change.Check!.Name!)}")],
            TableChangeKind.DropIndex => [TableSteps.Create(change, $"DROP INDEX {Names.Member(table.Item, change.Index!.Name)}")],
            TableChangeKind.DropColumn => [TableSteps.Create(change, $"{alter} DROP COLUMN {Names.Name(change.Before!.Name)}", true)],
            TableChangeKind.RenameColumn => [RenameColumn(table.Item, change.Name!, change.Column!.Name)],
            TableChangeKind.ChangeColumn => [TableText.Requirement($"{alter} ALTER COLUMN {Names.Name(change.Column!.Name)}", change.Column)],
            TableChangeKind.AddColumn => [TableSteps.Create(change, $"{alter} ADD COLUMN {SqliteColumns.Write(change.Column!, stored, Names, null)}")],
            TableChangeKind.AddCheck => [TableSteps.Create(change, $"{alter} ADD {Text.Check(change.Check!)}", true)],
            TableChangeKind.AddIndex => [TableSteps.Create(change, CreateIndex(table, change.Index!), true)],
            _ => [],
        };
    }

    /// <summary>Reports whether SQLite can make the changes only by copying the table.</summary>
    /// <param name="diff">Changes.</param>
    /// <param name="stored">Attributes of the stored columns.</param>
    /// <returns>Whether a rebuild is needed.</returns>
    private static bool NeedsRebuild(TableDiff diff, SqlDefinition stored)
    {
        foreach (var change in diff.Changes)
        {
            var isInPlace = change.Kind switch
            {
                TableChangeKind.DropCheck => !string.IsNullOrEmpty(change.Check!.Name),
                TableChangeKind.DropColumn => stored.Count("GENERATED") + stored.Count("AS") == 0,
                TableChangeKind.AddColumn => AddsInPlace(change.Column!),
                TableChangeKind.ChangeColumn => ChangesInPlace(change.Before!, change.Column!),
                TableChangeKind.RenameTable or TableChangeKind.RenameColumn or TableChangeKind.DropIndex or TableChangeKind.AddCheck or TableChangeKind.AddIndex => true,
                _ => false,
            };
            if (!isInPlace)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a column can be added without a copy.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether existing rows get a fixed value.</returns>
    private static bool AddsInPlace(ColumnModel column) => !column.IsIdentity && (string.IsNullOrWhiteSpace(column.Default) || SqlDefault.IsConstant(column.Default.Trim()));

    /// <summary>Reports whether a column can be changed without a copy.</summary>
    /// <param name="before">Stored column.</param>
    /// <param name="column">Requested column.</param>
    /// <returns>Whether only the requirement differs.</returns>
    private static bool ChangesInPlace(ColumnModel before, ColumnModel column) =>
        SqliteColumns.Same(before.Type, column.Type) && before with { Type = column.Type, Required = column.Required, Original = column.Original } == column;

    /// <summary>Reports whether a table is managed by an extension.</summary>
    /// <param name="definition">CREATE statement.</param>
    /// <returns>Whether it starts with CREATE VIRTUAL.</returns>
    private static bool IsVirtual(string definition)
    {
        var tokens = new SqlTokens(definition);
        return tokens.MoveNext() && tokens.MoveNext() && tokens.Is("VIRTUAL");
    }

    /// <summary>Recognizes the names by which the catalog reports parts without a name.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Whether nobody chose it.</returns>
    private static bool IsGenerated(string name)
    {
        var number = name.StartsWith(GeneratedReference, StringComparison.Ordinal) ? name.AsSpan(GeneratedReference.Length) : [];
        return name.StartsWith(GeneratedKey, StringComparison.OrdinalIgnoreCase) || (!number.IsEmpty && !number.ContainsAnyExceptInRange('0', '9'));
    }

    /// <summary>Removes the names that the catalog generates.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The definition as it was written.</returns>
    private static TableModel Standard(TableModel table) => table with
    {
        Keys = SqlList.Map(table.Keys, static key => key with { Name = Chosen(key.Name) }),
        ForeignKeys = SqlList.Map(table.ForeignKeys, static key => key with { Name = Chosen(key.Name) }),
        Checks = SqlList.Map(table.Checks, static check => check with { Name = Chosen(check.Name) }),
    };

    /// <summary>Selects a name chosen by a person.</summary>
    /// <param name="name">Name, or null.</param>
    /// <returns>The name, or null.</returns>
    private static string? Chosen(string? name) => string.IsNullOrEmpty(name) || IsGenerated(name) ? null : name;
}
