// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Maintains spatial, vector and collated indexes.</summary>
internal sealed partial class SqlTable
{
    /// <summary>Gets the spatial, vector and collated indexes.</summary>
    internal SqlMethodIndex[] Methods { get; private set; } = [];

    /// <summary>Adds an index and builds it when its version is current.</summary>
    /// <param name="definition">Declaration.</param>
    /// <param name="prepare">Whether to build derived structures now instead of at the first query.</param>
    /// <param name="token">Cancellation token.</param>
    internal void AddMethod(SqlMethodDefinition definition, bool prepare, CancellationToken token)
    {
        var rows = Data.Current.Rows;
        var index = SqlMethodIndex.Create(definition, Layout);
        if (!definition.Stale)
        {
            index = index.Apply(Records.Empty, rows, ((IDictionary<object, SqlRecord>)rows).Keys, token);
            if (prepare)
            {
                index.Prepare(rows, token);
            }
        }

        Methods = [.. Methods, index];
        IndexesChanged = true;
    }

    /// <summary>Builds an index again from the current rows with the current version.</summary>
    /// <param name="name">Stored index name.</param>
    /// <param name="token">Cancellation token.</param>
    /// <exception cref="FormatException">The index has no derived structure.</exception>
    internal void RebuildMethod(string name, CancellationToken token)
    {
        var current = Array.Find(Methods, item => name.Equals(item.Definition.Name, StringComparison.OrdinalIgnoreCase))
            ?? throw new FormatException($"REINDEX applies to spatial, vector and collated indexes. '{SqlQuotedNames.Decode(name)}' is always current.");
        Methods = Array.FindAll(Methods, item => item != current);
        AddMethod(current.Definition.Renew(), true, token);
    }

    /// <summary>Restores the indexes of a table whose rows were rewritten.</summary>
    /// <param name="source">Earlier table.</param>
    /// <param name="token">Cancellation token.</param>
    /// <exception cref="InvalidOperationException">An indexed column was removed.</exception>
    internal void RestoreMethods(SqlTable source, CancellationToken token)
    {
        foreach (var method in source.Methods)
        {
            var definition = method.Definition;
            if (Layout.Selectors.IndexOf(definition.Column) < 0)
            {
                throw new InvalidOperationException($"Column '{SqlQuotedNames.Decode(definition.Column)}' is used by index '{SqlQuotedNames.Decode(definition.Name)}'. Drop the index first.");
            }

            AddMethod(definition, true, token);
        }
    }
}
