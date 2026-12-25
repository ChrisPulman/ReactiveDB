// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Replaces a table, and every table that refers to it, for the changes that the ReactiveDB engine cannot make in place.</summary>
/// <remarks>The old tables move to a temporary schema, which keeps constraint and index names free and removes references between them in one step.</remarks>
internal sealed class NativeRebuild
{
    /// <summary>Name of the first part of the temporary schema.</summary>
    private const string SchemaPrefix = "rebuild_";

    /// <summary>Changed table with its stored name.</summary>
    private readonly CatalogItem _stored;

    /// <summary>Comparison with the stored table.</summary>
    private readonly TableDiff _diff;

    /// <summary>Tables to replace, starting with the changed one. The stored definitions already have current names.</summary>
    private readonly List<(TableModel Before, TableModel After)> _all = [];

    /// <summary>Names of the replaced tables.</summary>
    private readonly HashSet<string> _names = [];

    /// <summary>Temporary schema.</summary>
    private readonly CatalogItem _schema;

    /// <summary>Written steps.</summary>
    private readonly List<DesignStep> _steps = [];

    /// <summary>Initializes a new instance of the <see cref="NativeRebuild"/> class.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="diff">Comparison with the requested definition.</param>
    internal NativeRebuild(TableModel before, TableDiff diff)
    {
        _stored = before.Item;
        _diff = diff;
        var after = diff.After;
        _schema = new(CatalogKind.Schema, SchemaPrefix + after.Item.Name, Database: after.Item.Database);
        var kept = new List<ColumnModel>(after.Columns.Count);
        foreach (var column in after.Columns)
        {
            if (diff.Stored(column.Name) is { } stored)
            {
                kept.Add(stored with { Name = column.Name });
            }
        }

        _all.Add((after with { Columns = kept }, after));
        _all.AddRange(new ReferencingTables(NativeTables.Rules, before, after, diff.Renamed).All);
        foreach (var (table, _) in _all)
        {
            _ = _names.Add(NativeNames.Relation(table.Item));
        }
    }

    /// <summary>Writes the complete change.</summary>
    /// <returns>Ordered steps.</returns>
    /// <exception cref="ArgumentException">The table belongs to an attached database, where the engine cannot move tables between schemas.</exception>
    internal IReadOnlyList<DesignStep> Write()
    {
        Require.That(_schema.Database is null, $"Open {_schema.Database} on its own to make this change. The table has to be written again, which is not possible while its database is attached.");
        foreach (var change in _diff.Changes)
        {
            if (change.Kind is TableChangeKind.RenameTable or TableChangeKind.RenameColumn)
            {
                _steps.AddRange(NativeTables.Render(change));
            }
        }

        var schema = NativeTables.Schema(_schema);
        _steps.Add(new($"CREATE SCHEMA {schema}", "Prepare a place for the old rows"));
        for (var index = 0; index < _all.Count; index++)
        {
            var table = _all[index].Before.Item;
            _steps.Add(new($"ALTER TABLE {NativeNames.Relation(table)} RENAME TO {Old(index)}", $"Set the old table {table.Name} aside") { Replaces = index == 0 ? _stored : table });
        }

        for (var index = 0; index < _all.Count; index++)
        {
            Replace(index);
        }

        _steps.Add(new($"DROP SCHEMA {schema} CASCADE", _all.Count == 1 ? "Remove the old table" : "Remove the old tables"));
        AddIndexes();
        AddReferences();
        return _steps;
    }

    /// <summary>Joins the changes that the new definition contains.</summary>
    /// <param name="changes">Changes to a table.</param>
    /// <returns>The descriptions, separated by commas.</returns>
    private static string Describe(IReadOnlyList<TableChange> changes)
    {
        var parts = new List<string>();
        foreach (var change in changes)
        {
            if (change.Kind is TableChangeKind.RenameTable or TableChangeKind.RenameColumn)
            {
                continue;
            }

            foreach (var step in NativeTables.Render(change))
            {
                parts.Add(parts.Count == 0 ? step.Summary : char.ToLowerInvariant(step.Summary[0]) + step.Summary[1..]);
            }
        }

        return string.Join(SqlList.Comma, parts);
    }

    /// <summary>Names an old table.</summary>
    /// <param name="index">Table position.</param>
    /// <returns>The qualified name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Old(int index) => NativeNames.Relation(new(
        CatalogKind.Table,
        $"{_all[index].Before.Item.Name}_{(index + 1).ToString(CultureInfo.InvariantCulture)}",
        _schema.Name,
        Database: _schema.Database));

    /// <summary>Creates the indexes again, which the old tables lost.</summary>
    private void AddIndexes()
    {
        foreach (var (_, table) in _all)
        {
            foreach (var index in table.Indexes)
            {
                _steps.Add(NativeTables.CreateIndex(table, index));
            }
        }
    }

    /// <summary>Creates the references between the written tables, which need the rows of all of them.</summary>
    private void AddReferences()
    {
        foreach (var (_, table) in _all)
        {
            foreach (var key in table.ForeignKeys)
            {
                if (_names.Contains(NativeNames.Relation(key.Target)))
                {
                    _steps.Add(NativeTables.AddForeignKey(table, key));
                }
            }
        }
    }

    /// <summary>Creates a table with its new definition and copies its rows.</summary>
    /// <param name="index">Table position.</param>
    private void Replace(int index)
    {
        var (before, after) = _all[index];
        var outside = new List<ForeignKeyModel>();
        foreach (var key in after.ForeignKeys)
        {
            if (!_names.Contains(NativeNames.Relation(key.Target)))
            {
                outside.Add(key);
            }
        }

        var changes = index == 0 ? _diff.Changes : new TableDiff(before, after, NativeTables.Rules with { Refers = null }).Changes;
        var description = Describe(changes);
        var name = after.Item.Name;
        _steps.Add(new(
            NativeTables.CreateTable(after with { ForeignKeys = outside }),
            description.Length == 0 ? $"Create {name} again" : $"Create {name} again: {description}"));
        var removed = new List<string>();
        foreach (var change in changes)
        {
            if (change.Kind is TableChangeKind.DropColumn)
            {
                removed.Add(change.Before!.Name);
            }
        }

        _steps.Add(Copy(index, removed));
    }

    /// <summary>Copies the rows of a table, converted to their new types.</summary>
    /// <param name="index">Table position.</param>
    /// <param name="removed">Columns that are not copied.</param>
    /// <returns>The step.</returns>
    private DesignStep Copy(int index, List<string> removed)
    {
        var (before, after) = _all[index];
        var columns = new List<string>(after.Columns.Count);
        var values = new List<string>(after.Columns.Count);
        var loses = removed.Count != 0;
        foreach (var column in after.Columns)
        {
            if (before.Column(column.Name) is not { } stored)
            {
                continue;
            }

            var isSame = NativeTypes.Same(stored.Type, column.Type);
            var source = NativeNames.Column(column.Name);
            columns.Add(column.Name);
            values.Add(isSame ? source : $"CAST({source} AS {NativeTypes.Declared(column.Type)})");
            loses |= !isSame && NativeTypes.Loses(stored.Type, column.Type);
        }

        return new(
            $"INSERT INTO {NativeNames.Relation(after.Item)} ({string.Join(SqlList.Comma, columns)}) SELECT {string.Join(SqlList.Comma, values)} FROM {Old(index)}",
            removed.Count == 0 ? $"Copy the rows of {after.Item.Name}" : $"Copy the rows of {after.Item.Name} without {string.Join(SqlList.Comma, removed)}",
            true,
            loses);
    }
}
