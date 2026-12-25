// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes the steps that change one MySQL or MariaDB table. Numbering is removed before its key and added after the new one, because MySQL needs both together.</summary>
internal sealed class MySqlChange
{
    /// <summary>Stored definition.</summary>
    private readonly TableModel _before;

    /// <summary>Changes to make.</summary>
    private readonly TableDiff _diff;

    /// <summary>Writes the columns of the changed table.</summary>
    private readonly MySqlColumns _columns;

    /// <summary>Requested names of the columns that number rows at this point of the script.</summary>
#if NET11_0_OR_GREATER
    private readonly HashSet<string> _numbered = [with(MySqlTables.Rules.Names)];
#else
    private readonly HashSet<string> _numbered = new(MySqlTables.Rules.Names);
#endif

    /// <summary>Requested names of the columns whose numbering has been removed.</summary>
#if NET11_0_OR_GREATER
    private readonly HashSet<string> _released = [with(MySqlTables.Rules.Names)];
#else
    private readonly HashSet<string> _released = new(MySqlTables.Rules.Names);
#endif

    /// <summary>Keys that were added together with their column.</summary>
    private readonly HashSet<KeyModel> _added = [];

    /// <summary>Steps written so far.</summary>
    private readonly List<DesignStep> _steps = [];

    /// <summary>Initializes a new instance of the <see cref="MySqlChange"/> class.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    internal MySqlChange(TableModel before, TableModel after)
    {
        _before = MySqlTables.Standard(before);
        _diff = new(_before, MySqlTables.Standard(after), MySqlTables.Rules);
        _diff.RequireDefaults(before.Rows);
        MySqlTables.RequireSupported(_diff.After);
        _columns = new(before.Definition, _diff.Renamed);
        foreach (var column in _diff.After.Columns)
        {
            if (column.IsIdentity && _diff.Stored(column.Name) is { IsIdentity: true })
            {
                _ = _numbered.Add(column.Name);
            }
        }
    }

    /// <summary>Writes the steps.</summary>
    /// <returns>Ordered steps.</returns>
    internal IReadOnlyList<DesignStep> Write()
    {
        foreach (var change in _diff.Changes)
        {
            Write(change);
        }

        foreach (var column in _diff.After.Columns)
        {
            if (column.IsIdentity && _numbered.Add(column.Name))
            {
                _steps.Add(new($"{Alter(_diff.After.Item)} MODIFY COLUMN {_columns.Write(column, true)}", DesignText.Identity(column), true));
            }
        }

        return _steps;
    }

    /// <summary>Starts a statement that changes a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The start of the statement.</returns>
    private static string Alter(CatalogItem table) => $"ALTER TABLE {MySqlTables.Names.Relation(table)}";

    /// <summary>Quotes the name of a stored part.</summary>
    /// <param name="name">Name, or null.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Name(string? name) => MySqlTables.Names.Name(Require.Text(name, "The name of the constraint is unknown. Refresh the table and try again."));

    /// <summary>Writes the statement for a change that one statement makes.</summary>
    /// <param name="change">Change.</param>
    /// <param name="alter">Start of the statement.</param>
    /// <returns>The statement and whether every row is copied or checked, or null for other changes.</returns>
    private static (string Sql, bool Rewrites)? Simple(TableChange change, string alter) => change.Kind switch
    {
        TableChangeKind.RenameTable => ($"RENAME TABLE {MySqlTables.Names.Relation(change.Stored!)} TO {MySqlTables.Names.Relation(change.Table.Item)}", false),
        TableChangeKind.DropForeignKey => ($"{alter} DROP FOREIGN KEY {Name(change.ForeignKey!.Name)}", false),
        TableChangeKind.DropCheck => ($"{alter} DROP CONSTRAINT {Name(change.Check!.Name)}", false),
        TableChangeKind.DropIndex => ($"{alter} DROP INDEX {Name(change.Index!.Name)}", false),
        TableChangeKind.DropColumn => ($"{alter} DROP COLUMN {Name(change.Before!.Name)}", true),
        TableChangeKind.RenameColumn => ($"{alter} RENAME COLUMN {Name(change.Name)} TO {Name(change.Column!.Name)}", false),
        TableChangeKind.RenameKey => ($"{alter} RENAME INDEX {Name(change.Name)} TO {Name(change.Key!.Name)}", false),
        TableChangeKind.RenameIndex => ($"{alter} RENAME INDEX {Name(change.Name)} TO {Name(change.Index!.Name)}", false),
        TableChangeKind.AddCheck => ($"{alter} ADD {MySqlTables.Text.Check(change.Check!)}", true),
        TableChangeKind.AddIndex => (MySqlTables.CreateIndex(change.Table, change.Index!), true),
        TableChangeKind.AddForeignKey => ($"{alter} ADD {MySqlTables.Text.ForeignKey(change.ForeignKey!)}", true),
        _ => null,
    };

    /// <summary>Writes the place of a column.</summary>
    /// <param name="table">Requested definition.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The clause.</returns>
    private static string Place(TableModel table, string name)
    {
        var index = SqlList.IndexOf(SqlList.Map(table.Columns, static column => column.Name), name, StringComparer.Ordinal);
        return index == 0 ? " FIRST" : $" AFTER {MySqlTables.Names.Name(table.Columns[index - 1].Name)}";
    }

    /// <summary>Writes one change.</summary>
    /// <param name="change">Change.</param>
    private void Write(TableChange change)
    {
        var alter = Alter(change.Table.Item);
        if (Simple(change, alter) is var (sql, rewrites))
        {
            _steps.Add(TableSteps.Create(change, sql, rewrites));
            return;
        }

        switch (change.Kind)
        {
            case TableChangeKind.DropKey:
            {
                Release(change.Key!, alter);
                var target = change.Key!.IsPrimary ? "PRIMARY KEY" : $"INDEX {Name(change.Key.Name)}";
                _steps.Add(TableSteps.Create(change, $"{alter} DROP {target}", change.Key.IsPrimary));
                break;
            }

            case TableChangeKind.AddKey when !_added.Contains(change.Key!):
            {
                _steps.Add(TableSteps.Create(change, $"{alter} ADD {MySqlTables.Text.Key(change.Key!)}", true));
                break;
            }

            case TableChangeKind.AddColumn:
            {
                AddColumn(change, alter);
                break;
            }

            case TableChangeKind.ChangeColumn:
            {
                ChangeColumn(change, alter);
                break;
            }

            case TableChangeKind.MoveColumns:
            {
                _steps.Add(TableSteps.Create(change, $"{alter} {Moves(change)}", true));
                break;
            }

            default:
            {
                break;
            }
        }
    }

    /// <summary>Stops the numbering of a column before its key is removed.</summary>
    /// <param name="key">Stored key.</param>
    /// <param name="alter">Start of the statement.</param>
    private void Release(KeyModel key, string alter)
    {
        foreach (var name in key.Columns)
        {
            if (_before.Column(name) is not { IsIdentity: true } column)
            {
                continue;
            }

            _ = _released.Add(_diff.Renamed.Name(name));
            _ = _numbered.Remove(_diff.Renamed.Name(name));
            _steps.Add(new($"{alter} MODIFY COLUMN {new MySqlColumns(_before.Definition, null).Write(column, false)}", $"Stop numbering new rows in {name}", true));
        }
    }

    /// <summary>Adds a column at its place. A column that numbers rows is added together with its key.</summary>
    /// <param name="change">Change.</param>
    /// <param name="alter">Start of the statement.</param>
    private void AddColumn(TableChange change, string alter)
    {
        var column = change.Column!;
        var sql = $"{alter} ADD COLUMN {_columns.Write(column with { Original = string.Empty }, true)}{Place(change.Table, column.Name)}";
        if (column.IsIdentity)
        {
            var key = MySqlTables.KeyOf(change.Table, column.Name)!;
            _ = _added.Add(key);
            _ = _numbered.Add(column.Name);
            sql = $"{sql}, ADD {MySqlTables.Text.Key(key)}";
        }

        _steps.Add(TableSteps.Create(change, sql, true));
    }

    /// <summary>Writes the complete new definition of a column.</summary>
    /// <param name="change">Change.</param>
    /// <param name="alter">Start of the statement.</param>
    private void ChangeColumn(TableChange change, string alter)
    {
        var (before, column) = (change.Before!, change.Column!);
        var columns = change.IsElsewhere ? new(change.Table.Definition, null) : _columns;
        var isNumbered = change.IsElsewhere ? column.IsIdentity : _numbered.Contains(column.Name);
        var isRetyped = !MySqlTypes.Same(before.Type, column.Type);
        var isRequirement = before.Required != column.Required;
        if (!isRetyped && !isRequirement && IsNumberingOnly(before, column))
        {
            return;
        }

        var (stored, requested) = (MySqlTypes.Shape(before.Type), MySqlTypes.Shape(column.Type));
        var described = change with { Column = column with { IsIdentity = column.IsIdentity && before.IsIdentity } };
        _steps.Add(new(
            $"{alter} MODIFY COLUMN {columns.Write(column, isNumbered, isRetyped)}",
            TableSteps.Column(described, isRetyped),
            isRequirement || (isRetyped && !stored.OnlyWidens(requested)),
            isRetyped && stored.Loses(requested)));
    }

    /// <summary>Reports whether only the numbering changes, for which there is a step of its own.</summary>
    /// <param name="before">Stored column.</param>
    /// <param name="column">Requested column of the same type.</param>
    /// <returns>Whether the column needs no other change.</returns>
    private bool IsNumberingOnly(ColumnModel before, ColumnModel column) => column.IsIdentity || (_released.Contains(column.Name) && before.Default == column.Default);

    /// <summary>Writes the clauses that put every column in its place, in one statement so that the rows are copied once.</summary>
    /// <param name="change">Change.</param>
    /// <returns>The clauses.</returns>
    private string Moves(TableChange change)
    {
        var order = new List<string>(change.Order);
        var clauses = new List<string>();
        for (var index = 0; index < order.Count; index++)
        {
            var column = change.Table.Columns[index];
            if (order[index] == column.Name)
            {
                continue;
            }

            _ = order.Remove(column.Name);
            order.Insert(index, column.Name);
            clauses.Add($"MODIFY COLUMN {_columns.Write(column, _numbered.Contains(column.Name))}{Place(change.Table, column.Name)}");
        }

        return string.Join(SqlList.Comma, clauses);
    }
}
