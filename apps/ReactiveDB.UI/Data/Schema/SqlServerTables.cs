// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates and changes SQL Server tables.</summary>
internal static class SqlServerTables
{
    /// <summary>Product name in messages.</summary>
    private const string Source = "SQL Server";

    /// <summary>Kind of a table or constraint for the procedure that renames.</summary>
    private const string ObjectKind = "OBJECT";

    /// <summary>Schema of names without one.</summary>
    private const string DefaultSchema = "dbo";

    /// <summary>Gets the name syntax.</summary>
    internal static SqlNames Names { get; } = new('[', ']');

    /// <summary>Gets the comparison rules.</summary>
    internal static DiffRules Rules { get; } = new(Source, StringComparer.OrdinalIgnoreCase, Names.Name, Names.Relation, SqlServerTypes.Same)
    {
        Refers = SqlServerTypes.Same,
        LocksReferences = true,
        LocksTargets = true,
        LocksColumns = true,
        LocksNames = true,
        DefaultMethod = "NONCLUSTERED",
        Renames = [TableChangeKind.RenameKey, TableChangeKind.RenameCheck, TableChangeKind.RenameForeignKey, TableChangeKind.RenameIndex],
    };

    /// <summary>Gets the writer of the common parts of a definition.</summary>
    private static TableText Text { get; } = new(Names.Name, Names.Relation) { Restricts = false };

    /// <summary>Changes the descriptions of a table and its columns.</summary>
    /// <param name="before">Stored definition, or null for a new table.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IReadOnlyList<DesignStep> Describe(TableModel? before, TableModel after) => TableComments.Write(before, after, (column, stored, text) =>
    {
        const string property = "N'MS_Description'";
        var level = column is null ? string.Empty : $", N'COLUMN', {SqlServerLiteral.National(column.Name)}";
        var target = $"N'SCHEMA', {SqlServerLiteral.National(after.Item.Schema ?? DefaultSchema)}, N'TABLE', {SqlServerLiteral.National(after.Item.Name)}{level}";
        return text is null
            ? $"EXEC sp_dropextendedproperty {property}, {target}"
            : $"EXEC {(stored is null ? "sp_addextendedproperty" : "sp_updateextendedproperty")} {property}, {SqlServerLiteral.National(text)}, {target}";
    });

    /// <summary>Creates a table and its indexes.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Create(TableModel table)
    {
        TableChecks.Validate(table, Rules.Names);
        var stored = new SqlDefinition(table.Definition);
        var sql = Text.Create(table.Item, SqlList.Map(table.Columns, column => Column(column, stored)), table.Keys, table.Checks, table.ForeignKeys);
        var steps = new List<DesignStep> { new(sql, $"Create table {table.Item.Name}") };
        foreach (var index in table.Indexes)
        {
            steps.Add(new(CreateIndex(table, index), DesignText.Index("Add", index)));
        }

        return steps;
    }

    /// <summary>Compares two definitions of a table.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>What differs.</returns>
    internal static TableDiff Compare(TableModel before, TableModel after) => new(before, after, Rules);

    /// <summary>Changes a table.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Alter(TableModel before, TableModel after)
    {
        var diff = Compare(before, after);
        diff.RequireDefaults(before.Rows);
        var stored = new SqlDefinition(before.Definition);
        var steps = new List<DesignStep>();
        foreach (var change in diff.Changes)
        {
            steps.AddRange(Render(change, stored));
        }

        return steps;
    }

    /// <summary>Renames a table, view or sequence, or moves it to another schema.</summary>
    /// <param name="stored">Stored entry.</param>
    /// <param name="requested">Requested entry.</param>
    /// <returns>Ordered steps.</returns>
    internal static IReadOnlyList<DesignStep> Rename(CatalogItem stored, CatalogItem requested)
    {
        var steps = new List<DesignStep>();
        var moved = stored with { Schema = requested.Schema };
        if (stored.Schema != requested.Schema)
        {
            var schema = Require.Text(requested.Schema, $"Choose the schema of {requested.Name}.");
            steps.Add(new($"ALTER SCHEMA {Names.Name(schema)} TRANSFER {Names.Relation(stored)}", DesignText.Rename(stored, moved)));
        }

        if (stored.Name != requested.Name)
        {
            steps.Add(new(Rename(Names.Relation(moved), requested.Name, ObjectKind), DesignText.Rename(moved, requested)));
        }

        return steps;
    }

    /// <summary>Runs a statement that has to be the first one of its batch.</summary>
    /// <param name="statement">Statement.</param>
    /// <returns>The statement for any position of a script.</returns>
    internal static string Alone(string statement) => $"EXEC({SqlServerLiteral.National(statement)})";

    /// <summary>Calls the procedure that renames an entry.</summary>
    /// <param name="name">Stored SQL name.</param>
    /// <param name="requested">Requested name without quotes.</param>
    /// <param name="kind">Kind of entry.</param>
    /// <returns>The statement.</returns>
    private static string Rename(string name, string requested, string kind) =>
        $"EXEC sp_rename {SqlServerLiteral.National(name)}, {SqlServerLiteral.National(requested)}, N'{kind}'";

    /// <summary>Writes one change.</summary>
    /// <param name="change">Change.</param>
    /// <param name="stored">Attributes of the stored columns.</param>
    /// <returns>Ordered steps.</returns>
    private static IReadOnlyList<DesignStep> Render(TableChange change, SqlDefinition stored)
    {
        var table = change.Table;
        var name = Names.Relation(table.Item);
        var alter = $"ALTER TABLE {name}";
        return change.Kind switch
        {
            TableChangeKind.RenameTable => Rename(change.Stored!, table.Item),
            TableChangeKind.DropForeignKey => [TableSteps.Create(change, $"{alter} DROP CONSTRAINT {Constraint(change.ForeignKey!.Name)}")],
            TableChangeKind.DropCheck => [TableSteps.Create(change, $"{alter} DROP CONSTRAINT {Constraint(change.Check!.Name)}")],
            TableChangeKind.DropIndex => [TableSteps.Create(change, $"DROP INDEX {Names.Name(change.Index!.Name)} ON {name}")],
            TableChangeKind.DropKey => [TableSteps.Create(change, $"{alter} DROP CONSTRAINT {Constraint(change.Key!.Name)}")],
            TableChangeKind.DropColumn => DropColumn(change, alter),
            TableChangeKind.RenameColumn => [TableSteps.Create(change, Rename($"{name}.{Names.Name(change.Name!)}", change.Column!.Name, "COLUMN"))],
            TableChangeKind.ChangeColumn => ChangeColumn(change, alter, change.IsElsewhere ? new(table.Definition) : stored),
            TableChangeKind.AddColumn => [TableSteps.Create(change, $"{alter} ADD {NewColumn(change.Column!)}", HasValue(change.Column!))],
            TableChangeKind.RenameKey => [RenameConstraint(change, change.Key!.Name!)],
            TableChangeKind.AddKey => [TableSteps.Create(change, $"{alter} ADD {Text.Key(change.Key!)}", true)],
            TableChangeKind.RenameCheck => [RenameConstraint(change, change.Check!.Name!)],
            TableChangeKind.AddCheck => [TableSteps.Create(change, $"{alter} ADD {Text.Check(change.Check!)}", true)],
            TableChangeKind.RenameIndex => [TableSteps.Create(change, Rename($"{name}.{Names.Name(change.Name!)}", change.Index!.Name, "INDEX"))],
            TableChangeKind.AddIndex => [TableSteps.Create(change, CreateIndex(table, change.Index!), true)],
            TableChangeKind.RenameForeignKey => [RenameConstraint(change, change.ForeignKey!.Name!)],
            TableChangeKind.AddForeignKey => [TableSteps.Create(change, $"{alter} ADD {Text.ForeignKey(change.ForeignKey!)}", true)],
            _ => [],
        };
    }

    /// <summary>Renames a key, check or reference.</summary>
    /// <param name="change">Change.</param>
    /// <param name="name">Requested name.</param>
    /// <returns>The step.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DesignStep RenameConstraint(TableChange change, string name) =>
        TableSteps.Create(change, Rename(Names.Member(change.Table.Item, change.Name!), name, ObjectKind));

    /// <summary>Quotes the name of a stored constraint.</summary>
    /// <param name="name">Name, or null.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Constraint(string? name) => Names.Name(Require.Text(name, "The name of the constraint is unknown. Refresh the table and try again."));

    /// <summary>Reports whether existing rows get a value in a new column.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether they do.</returns>
    private static bool HasValue(ColumnModel column) => column.IsIdentity || (string.IsNullOrWhiteSpace(column.Computed) && !string.IsNullOrWhiteSpace(column.Default));

    /// <summary>Writes a column that is added to a table with rows.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The clause.</returns>
    private static string NewColumn(ColumnModel column)
    {
        // Existing rows would otherwise keep a missing value in an optional column.
        var fills = !column.Required && !column.IsIdentity && HasValue(column);
        return Column(column, new(null)) + (fills ? " WITH VALUES" : string.Empty);
    }

    /// <summary>Writes a column definition.</summary>
    /// <param name="column">Column.</param>
    /// <param name="stored">Attributes of the stored columns.</param>
    /// <returns>The clause.</returns>
    private static string Column(ColumnModel column, SqlDefinition stored)
    {
        var name = Names.Name(column.Name);
        if (!string.IsNullOrWhiteSpace(column.Computed))
        {
            var isStored = column.Required || stored.Has(column.Original ?? column.Name, "PERSISTED");
            return $"{name} AS ({column.Computed.Trim()}){(isStored ? " PERSISTED" : string.Empty)}{(column.Required ? " NOT NULL" : string.Empty)}";
        }

        var text = new StringBuilder(Declaration(column, stored));
        if (column.IsIdentity)
        {
            _ = text.Append(" IDENTITY(1,1)");
        }
        else if (!string.IsNullOrWhiteSpace(column.Default))
        {
            _ = text.Append(" DEFAULT (").Append(column.Default.Trim()).Append(')');
        }

        return text.ToString();
    }

    /// <summary>Writes the name, type, collation and requirement of a column.</summary>
    /// <param name="column">Column.</param>
    /// <param name="stored">Attributes of the stored columns.</param>
    /// <returns>The clause.</returns>
    private static string Declaration(ColumnModel column, SqlDefinition stored)
    {
        var type = Require.Text(column.Type, $"Choose a type for {column.Name}.");
        var collation = SqlServerTypes.Shape(type).Family is TypeFamily.Text ? stored.After(column.Original ?? column.Name, "COLLATE") : null;
        return $"{Names.Name(column.Name)} {type}{(string.IsNullOrEmpty(collation) ? string.Empty : $" COLLATE {collation}")}{(column.Required ? " NOT NULL" : " NULL")}";
    }

    /// <summary>Writes the statement that creates an index.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Index.</param>
    /// <returns>The statement.</returns>
    private static string CreateIndex(TableModel table, IndexModel index)
    {
        var method = index.Method?.Trim().ToUpperInvariant();
        var kind = string.IsNullOrEmpty(method) || method == Rules.DefaultMethod ? string.Empty : $"{method} ";
        var filter = string.IsNullOrWhiteSpace(index.Filter) ? string.Empty : $" WHERE {index.Filter.Trim()}";
        var parts = Text.Parts(index, table, expression =>
            throw new ArgumentException($"{Source} indexes contain only columns. Add a computed column for {expression} and use it in index {index.Name}."));
        return $"CREATE {(index.IsUnique ? "UNIQUE " : string.Empty)}{kind}INDEX {Names.Name(index.Name)} ON {Names.Relation(table.Item)} ({parts}){IndexPart.Included(index.Definition)}{filter}";
    }

    /// <summary>Writes the statement that removes the default of a column. The default is a constraint whose name only the catalog knows.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The statement, which does nothing when there is no default.</returns>
    private static string DropDefault(CatalogItem table, string column)
    {
        var name = Names.Relation(table);
        return Alone($"""
            DECLARE @sql nvarchar(max) = (SELECT {SqlServerLiteral.National($"ALTER TABLE {name} DROP CONSTRAINT ")} + QUOTENAME(d.name) FROM sys.default_constraints AS d
            INNER JOIN sys.columns AS c ON c.object_id = d.parent_object_id AND c.column_id = d.parent_column_id
            WHERE d.parent_object_id = OBJECT_ID({SqlServerLiteral.National(name)}) AND c.name = {SqlServerLiteral.National(column)});
            EXEC(@sql)
            """);
    }

    /// <summary>Removes a column after its default.</summary>
    /// <param name="change">Change.</param>
    /// <param name="alter">Start of the statement.</param>
    /// <returns>Ordered steps.</returns>
    private static IReadOnlyList<DesignStep> DropColumn(TableChange change, string alter)
    {
        var column = change.Before!;
        var step = TableSteps.Create(change, $"{alter} DROP COLUMN {Names.Name(column.Name)}");
        return string.IsNullOrWhiteSpace(column.Default)
            ? [step]
            : [new(DropDefault(change.Table.Item, column.Name), DesignText.Default(column with { Default = null })), step];
    }

    /// <summary>Changes a column. A default has to be removed while the type changes.</summary>
    /// <param name="change">Change.</param>
    /// <param name="alter">Start of the statement.</param>
    /// <param name="stored">Attributes of the stored columns.</param>
    /// <returns>Ordered steps.</returns>
    private static List<DesignStep> ChangeColumn(TableChange change, string alter, SqlDefinition stored)
    {
        var (before, column) = (change.Before!, change.Column!);
        Require.That(before.IsIdentity == column.IsIdentity, $"{Source} cannot start or stop numbering the rows of a stored column. Add another column instead of {column.Name}.");
        var steps = new List<DesignStep>();
        var isRetyped = !SqlServerTypes.Same(before.Type, column.Type);
        var isNewDefault = isRetyped || before.Default?.Trim() != column.Default?.Trim();
        if (isNewDefault && !string.IsNullOrWhiteSpace(before.Default))
        {
            steps.Add(new(DropDefault(change.Table.Item, column.Name), DesignText.Default(column with { Default = null })));
        }

        if (isRetyped || before.Required != column.Required)
        {
            steps.Add(Declare(change, $"{alter} ALTER COLUMN {Declaration(column, stored)}", isRetyped));
        }

        if (isNewDefault && !string.IsNullOrWhiteSpace(column.Default))
        {
            steps.Add(new($"{alter} ADD DEFAULT ({column.Default.Trim()}) FOR {Names.Name(column.Name)}", DesignText.Default(column)));
        }

        return steps;
    }

    /// <summary>Creates the step that changes the type and requirement of a column.</summary>
    /// <param name="change">Change.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="isRetyped">Whether the type changes.</param>
    /// <returns>The step.</returns>
    private static DesignStep Declare(TableChange change, string sql, bool isRetyped)
    {
        var (before, column) = (change.Before!, change.Column!);
        var (stored, requested) = (SqlServerTypes.Shape(before.Type), SqlServerTypes.Shape(column.Type));
        var summary = TableSteps.Column(change with { Column = column with { Default = before.Default } }, isRetyped);
        return new(sql, summary, before.Required != column.Required || !stored.OnlyWidens(requested), isRetyped && stored.Loses(requested));
    }
}
