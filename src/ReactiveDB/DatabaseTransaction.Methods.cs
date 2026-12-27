// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Changes spatial, vector and collated indexes.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Creates or rebuilds an index.</summary>
    /// <param name="statement">Parsed statement.</param>
    /// <param name="token">Cancellation token.</param>
    /// <exception cref="FormatException">The relation is not a SQL table.</exception>
    /// <exception cref="InvalidOperationException">The index name is used.</exception>
    /// <exception cref="KeyNotFoundException">The index to rebuild does not exist.</exception>
    private void ChangeMethod(SqlMethodStatement statement, CancellationToken token)
    {
        var owners = _owners ??= Owners();
        var exists = owners.TryGetValue(statement.Index, out var owner);
        if (statement.Definition is not { } definition)
        {
            ((SqlTable)Writable(exists ? owner! : throw new KeyNotFoundException($"Unknown index '{SqlSchemaNames.Display(statement.Index)}'."))).RebuildMethod(statement.Index, token);
            return;
        }

        if (exists)
        {
            _ = statement.Preserve ? owner : throw new InvalidOperationException($"Index '{SqlSchemaNames.Display(statement.Index)}' already exists.");
            return;
        }

        var destination = Writable(statement.Table) as SqlTable ?? throw new FormatException("Indexes require a SQL-created table.");
        destination.AddMethod(definition, true, token);
        owners.Add(statement.Index, statement.Table);
    }
}
