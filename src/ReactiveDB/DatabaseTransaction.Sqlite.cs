// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stages fully materialized SQLite imports through normal transaction validation.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Stages a new validated table without replacing an existing catalog object.</summary>
    /// <param name="name">Validated destination catalog key.</param>
    /// <param name="table">Detached imported table owned by this transaction.</param>
    /// <exception cref="InvalidOperationException">The destination already exists.</exception>
    /// <exception cref="KeyNotFoundException">The owning schema does not exist.</exception>
    /// <remarks>The importer binds and restores the complete relation graph before staging these tables.</remarks>
    internal void StageSqliteTable(string name, SqlTable table)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(table);
        var (schema, _) = SqlSchemaNames.Split(name);
        _ = NameScope().Schema(schema);
        if (Contains(name))
        {
            throw new InvalidOperationException("Table already exists.");
        }

        var indexes = ValidateSqliteIndexes(table);
        ValidateDefaults(table);
        _writes.Add(name, table);
        if (indexes is not null)
        {
            foreach (var index in indexes)
            {
                _owners!.Add(index, name);
            }
        }
    }

    /// <summary>Checks imported standalone index names without mutating ownership or staged state.</summary>
    /// <param name="table">Detached imported table.</param>
    /// <returns>New standalone names, or null when the table has none.</returns>
    /// <exception cref="InvalidOperationException">An index name already belongs to another index.</exception>
    private HashSet<string>? ValidateSqliteIndexes(SqlTable table)
    {
        if (table.Indexes.Length == table.Layout.EmptyIndexes.Length && table.Lookups.Length == 0)
        {
            return null;
        }

        var owners = _owners ??= Owners();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = table.Layout.EmptyIndexes.Length; index < table.Indexes.Length; index++)
        {
            var name = table.Indexes[index].Name!;
            if (owners.ContainsKey(name) || !names.Add(name))
            {
                throw new InvalidOperationException($"Index '{name}' already exists.");
            }
        }

        foreach (var lookup in table.Lookups)
        {
            var name = lookup.Projection.Name!;
            if (owners.ContainsKey(name) || !names.Add(name))
            {
                throw new InvalidOperationException($"Index '{name}' already exists.");
            }
        }

        return names;
    }
}
