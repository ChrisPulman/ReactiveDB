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

        ValidateDefaults(table);
        var relations = SqlRelations.Create(this, name, table);
        _writes.Add(name, table);
        Relations = relations;
        _owners = null;
    }
}
