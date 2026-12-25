// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes the steps that replace a SQLite table with a copy. The copy keeps the stored names, and SQLite renames them afterwards together with views and triggers.</summary>
internal sealed class SqliteRebuild
{
    /// <summary>Temporary table whose condition stops the script when a row refers to a missing row.</summary>
    private const string Verification = "temp.\"_missing_rows\"";

    /// <summary>Table that remembers the last number of each numbered table.</summary>
    private const string Counters = "sqlite_sequence";

    /// <summary>Stored definition.</summary>
    private readonly TableModel _before;

    /// <summary>Changes to make.</summary>
    private readonly TableDiff _diff;

    /// <summary>Attributes of the stored columns.</summary>
    private readonly SqlDefinition _stored;

    /// <summary>Requested definition with the stored names of kept columns.</summary>
    private readonly TableModel _copy;

    /// <summary>New columns whose name is still in use while the rows are copied, with their name in the copy.</summary>
    private readonly List<(string Copy, string Requested)> _waiting = [];

    /// <summary>Steps written so far.</summary>
    private readonly List<DesignStep> _steps = [];

    /// <summary>Initializes a new instance of the <see cref="SqliteRebuild"/> class.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="diff">Changes to make.</param>
    /// <param name="stored">Attributes of the stored columns.</param>
    /// <exception cref="ArgumentException">The table has a part that a copy would lose.</exception>
    internal SqliteRebuild(TableModel before, TableDiff diff, SqlDefinition stored)
    {
        var name = before.Item.Name;
        Require.That(stored.Count("CHECK") <= before.Checks.Count, $"{name} has a check that cannot be read. Change the table with a script, so that the check is not lost.");
        Require.That(stored.Count("CONFLICT") + stored.Count("DEFERRABLE") == 0, $"{name} uses ON CONFLICT or DEFERRABLE. Change the table with a script, so that they are not lost.");
        _before = before;
        _diff = diff;
        _stored = stored;
        _copy = Copy(diff.After);
    }

    /// <summary>Writes the steps.</summary>
    /// <returns>Ordered steps.</returns>
    internal IReadOnlyList<DesignStep> Write()
    {
        var table = _before.Item;
        var fresh = table with { Name = $"_new_{table.Name}" };
        _steps.Add(new("PRAGMA foreign_keys = OFF", "Pause the checks of references") { OutsideTransaction = true });
        _steps.Add(new(SqliteTables.CreateTable(_copy, fresh, _stored), $"Create a new {table.Name}: {Summary()}"));
        _steps.Add(Fill(fresh));
        if (_stored.Count("AUTOINCREMENT") != 0 && SqliteColumns.Identity(_copy) is not null)
        {
            KeepCounter(fresh);
        }

        _steps.Add(new($"DROP TABLE {SqliteTables.Names.Relation(table)}", $"Delete the old {table.Name}"));

        // Without this setting SQLite rejects the new name while a view reads the removed table.
        _steps.Add(new("PRAGMA legacy_alter_table = ON", "Keep views as they are"));
        _steps.Add(new($"ALTER TABLE {SqliteTables.Names.Relation(fresh)} RENAME TO {SqliteTables.Names.Name(table.Name)}", $"Use the new {table.Name}"));
        _steps.Add(new("PRAGMA legacy_alter_table = OFF", "Follow new names in views again"));
        Restore();
        Verify();
        Rename();
        _steps.Add(new("PRAGMA foreign_keys = ON", "Resume the checks of references") { OutsideTransaction = true });
        return _steps;
    }

    /// <summary>Adds the schema to the name in the stored statement of an index or trigger.</summary>
    /// <param name="definition">Stored statement.</param>
    /// <param name="kind">Word before the name.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <returns>The statement for the same schema.</returns>
    private static string Qualify(string definition, string kind, string? schema)
    {
        var tokens = new SqlTokens(definition);
        while (tokens.MoveNext() && !tokens.Is(kind))
        {
            _ = tokens.End;
        }

        _ = tokens.MoveNext();
        while (tokens.Is("IF") || tokens.Is("NOT") || tokens.Is("EXISTS"))
        {
            _ = tokens.MoveNext();
        }

        return string.IsNullOrEmpty(schema) ? definition : $"{definition[..tokens.Start]}{SqliteTables.Names.Name(schema)}.{definition[tokens.Start..]}";
    }

    /// <summary>Gives the requested definition the stored names.</summary>
    /// <param name="after">Requested definition.</param>
    /// <returns>The definition of the copy.</returns>
    private TableModel Copy(TableModel after)
    {
        var used = new HashSet<string>(SqliteTables.Rules.Names);
        foreach (var column in after.Columns)
        {
            _ = used.Add(column.Original ?? column.Name);
        }

        var names = new Dictionary<string, string>(SqliteTables.Rules.Names);
        foreach (var column in after.Columns)
        {
            var name = column.Original ?? column.Name;
            if (column.Original is null && IsStored(column.Name))
            {
                name = $"_new_{column.Name}";
                _waiting.Add((name, column.Name));
            }

            if (name != column.Name)
            {
                names.Add(column.Name, name);
            }
        }

        var rename = new SqlRename(names, SqliteTables.Names.Name);
        return after with
        {
            Item = _before.Item,
            Columns = SqlList.Map(after.Columns, column => column with { Name = rename.Name(column.Name), Computed = rename.Optional(column.Computed) }),
            Keys = SqlList.Map(after.Keys, key => key with { Columns = rename.Names(key.Columns) }),
            Checks = SqlList.Map(after.Checks, check => check with { Expression = rename.Text(check.Expression) }),
            ForeignKeys = SqlList.Map(after.ForeignKeys, key => Own(key with { Columns = rename.Names(key.Columns) }, after.Item, rename)),
            Indexes = SqlList.Map(after.Indexes, index => index with { Parts = SqlList.Map(index.Parts, rename.Part), Filter = rename.Optional(index.Filter) }),
        };
    }

    /// <summary>Points a reference to the table itself at its stored name.</summary>
    /// <param name="key">Reference.</param>
    /// <param name="requested">Requested entry.</param>
    /// <param name="rename">Stored name of each renamed column.</param>
    /// <returns>The reference in the copy.</returns>
    private ForeignKeyModel Own(ForeignKeyModel key, CatalogItem requested, SqlRename rename) =>
        SqliteTables.Rules.Relation(key.Target) == SqliteTables.Rules.Relation(requested) ? key with { Target = _before.Item, TargetColumns = rename.Names(key.TargetColumns) } : key;

    /// <summary>Reports whether a kept column still has a name in the copy.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Whether the name is in use.</returns>
    private bool IsStored(string name)
    {
        foreach (var column in _diff.After.Columns)
        {
            if (column.Original is { } original && SqliteTables.Rules.Names.Equals(original, name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Describes the changes that need the copy.</summary>
    /// <returns>The description.</returns>
    private string Summary()
    {
        var parts = new List<string>();
        foreach (var change in _diff.Changes)
        {
            if (change.Kind is TableChangeKind.RenameColumn or TableChangeKind.RenameTable or TableChangeKind.AddIndex or TableChangeKind.DropIndex)
            {
                continue;
            }

            var text = change.Kind is TableChangeKind.ChangeColumn
                ? TableSteps.Column(change, !SqliteColumns.Same(change.Before!.Type, change.Column!.Type))
                : TableSteps.Create(change, string.Empty).Summary;
            parts.Add(char.ToLowerInvariant(text[0]) + text[1..]);
        }

        return string.Join(SqlList.Comma, parts);
    }

    /// <summary>Copies the rows. SQLite converts values to the new types and keeps those that do not convert.</summary>
    /// <param name="fresh">New table.</param>
    /// <returns>The step.</returns>
    private DesignStep Fill(CatalogItem fresh)
    {
        var names = new List<string>();
        foreach (var column in _copy.Columns)
        {
            if (column.Original is not null && string.IsNullOrWhiteSpace(column.Computed))
            {
                names.Add(SqliteTables.Names.Name(column.Name));
            }
        }

        var removed = new List<string>();
        foreach (var change in _diff.Changes)
        {
            if (change.Kind is TableChangeKind.DropColumn)
            {
                removed.Add(change.Before!.Name);
            }
        }

        var columns = string.Join(SqlList.Comma, names);
        return new(
            $"INSERT INTO {SqliteTables.Names.Relation(fresh)} ({columns}) SELECT {columns} FROM {SqliteTables.Names.Relation(_before.Item)}",
            removed.Count == 0 ? $"Copy the rows of {_before.Item.Name}" : $"Copy the rows of {_before.Item.Name} without {string.Join(SqlList.Comma, removed)}",
            true,
            removed.Count != 0);
    }

    /// <summary>Keeps the last number that the table gave to a row, even when that row was deleted.</summary>
    /// <param name="fresh">New table.</param>
    private void KeepCounter(CatalogItem fresh)
    {
        var counters = SqliteTables.Names.Member(fresh, Counters);
        var name = SqlName.Literal(fresh.Name);
        _steps.Add(new($"DELETE FROM {counters} WHERE name = {name}", "Reset the counter of the new table"));
        _steps.Add(new(
            $"INSERT INTO {counters} (name, seq) SELECT {name}, seq FROM {counters} WHERE name = {SqlName.Literal(_before.Item.Name)}",
            $"Keep the last number of {_before.Item.Name}"));
    }

    /// <summary>Creates indexes and triggers again. Unchanged ones use their stored statement.</summary>
    private void Restore()
    {
        var added = new HashSet<string>(SqliteTables.Rules.Names);
        foreach (var change in _diff.Changes)
        {
            if (change.Kind is TableChangeKind.AddIndex)
            {
                _ = added.Add(change.Index!.Name);
            }
        }

        foreach (var index in _copy.Indexes)
        {
            var isStored = !added.Contains(index.Name) && !string.IsNullOrWhiteSpace(index.Definition);
            var sql = isStored ? Qualify(index.Definition!, "INDEX", _before.Item.Schema) : SqliteTables.CreateIndex(_copy, index);
            _steps.Add(new(sql, DesignText.Index(added.Contains(index.Name) ? "Add" : "Restore", index), true));
        }

        foreach (var trigger in _before.Triggers)
        {
            var definition = Require.Text(trigger.Definition, $"The definition of trigger {trigger.Name} cannot be read. Change the table with a script, so that the trigger is not lost.");
            _steps.Add(new(Qualify(definition, "TRIGGER", _before.Item.Schema), $"Restore trigger {trigger.Name}"));
        }
    }

    /// <summary>Stops the script when a reference is new or its columns changed and a row refers to a missing row.</summary>
    private void Verify()
    {
        var isChanged = false;
        foreach (var change in _diff.Changes)
        {
            isChanged |= change.Kind is TableChangeKind.AddForeignKey || (change.Kind is TableChangeKind.ChangeColumn && !SqliteColumns.Same(change.Before!.Type, change.Column!.Type));
        }

        if (!isChanged || _copy.ForeignKeys.Count == 0)
        {
            return;
        }

        var name = _before.Item.Name;
        var schema = string.IsNullOrEmpty(_before.Item.Schema) ? "main" : _before.Item.Schema;
        _steps.Add(new(
            $"""
            CREATE TABLE {Verification} (found INTEGER, CONSTRAINT {SqliteTables.Names.Name($"a row of {name} refers to a missing row")} CHECK (found = 0));
            INSERT INTO {Verification} SELECT count(*) FROM pragma_foreign_key_check({SqlName.Literal(name)}, {SqlName.Literal(schema)});
            DROP TABLE {Verification}
            """,
            $"Check the references of {name}",
            true));
    }

    /// <summary>Applies the requested names.</summary>
    private void Rename()
    {
        foreach (var change in _diff.Changes)
        {
            if (change.Kind is TableChangeKind.RenameColumn)
            {
                _steps.Add(SqliteTables.RenameColumn(_before.Item, change.Name!, change.Column!.Name));
            }
        }

        foreach (var (copy, requested) in _waiting)
        {
            _steps.Add(SqliteTables.RenameColumn(_before.Item, copy, requested) with { Summary = $"Name the new column {requested}" });
        }

        if (_before.Item.Name != _diff.After.Item.Name)
        {
            _steps.AddRange(SqliteTables.Rename(_before.Item, _diff.After.Item));
        }
    }
}
