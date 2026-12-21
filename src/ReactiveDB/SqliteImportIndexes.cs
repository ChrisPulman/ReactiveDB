// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Builds supported explicit SQLite indexes on detached imported tables.</summary>
internal static class SqliteImportIndexes
{
    /// <summary>Scans the schema once and builds indexes only for selected, fully loaded tables.</summary>
    /// <param name="source">Caller-owned snapshot.</param>
    /// <param name="targets">Loaded tables and unsupported column collations by source name.</param>
    /// <param name="token">Cancellation during enumeration and index construction.</param>
    /// <returns>Completion of all supported index builds.</returns>
    internal static async ValueTask ApplyAsync(SqliteSnapshot source, Dictionary<string, (SqlTable Table, HashSet<string>? NonBinary)> targets, CancellationToken token)
    {
        var cursor = source.ReadSchemaAsync(token).GetAsyncEnumerator(token);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var entry = cursor.Current;
                token.ThrowIfCancellationRequested();
                if (!entry.Type.Equals("index", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!targets.TryGetValue(entry.TableName, out var target)
                    || !SqliteImportIndex.TryRead(entry, out var columns, out var unique, target.NonBinary))
                {
                    continue;
                }

                target.Table.AddIndex(entry.Name, columns, unique, token);
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Records columns whose default collation cannot be represented by a binary index.</summary>
    /// <param name="info">Source column metadata.</param>
    /// <returns>The nonbinary columns, or null for an entirely binary table.</returns>
    internal static HashSet<string>? NonBinaryColumns(SqliteTableInfo info)
    {
        HashSet<string>? names = null;
        foreach (var column in info.Columns)
        {
            if (!column.HasNonBinaryCollation)
            {
                continue;
            }

#if NET11_0_OR_GREATER
            names ??= [with(StringComparer.OrdinalIgnoreCase)];
#else
            names ??= new(StringComparer.OrdinalIgnoreCase);
#endif
            _ = names.Add(column.Name);
        }

        return names;
    }
}
