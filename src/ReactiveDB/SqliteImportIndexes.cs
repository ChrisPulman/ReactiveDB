// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Builds supported explicit SQLite indexes on detached imported tables.</summary>
internal static class SqliteImportIndexes
{
    /// <summary>Plans selected tables and explicit indexes in one catalog pass.</summary>
    /// <param name="source">Caller-owned snapshot.</param>
    /// <param name="tables">Selected tables, or empty for all user tables.</param>
    /// <param name="indexMode">Policy for unsupported indexes.</param>
    /// <param name="token">Cancellation during catalog inspection.</param>
    /// <returns>Selected entries, their plans and explicit index definitions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The requested mode is unknown.</exception>
    /// <exception cref="NotSupportedException">A required index cannot be reproduced.</exception>
    internal static async ValueTask<(SqliteSchemaEntry[] Entries, Dictionary<string, SqliteImportPlan> Plans, List<(SqliteSchemaEntry Entry, string[] Columns, bool Unique)> Indexes)> PlanAsync(
        SqliteSnapshot source,
        IReadOnlyList<string> tables,
        SqliteIndexImportMode indexMode,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(tables);
        if (indexMode is not (SqliteIndexImportMode.Supported or SqliteIndexImportMode.RequireAll))
        {
            throw new ArgumentOutOfRangeException(nameof(indexMode));
        }

        token.ThrowIfCancellationRequested();
        var (entries, candidates) = await SqliteImportCatalog.SelectAsync(source, tables, token).ConfigureAwait(false);
        var plans = new Dictionary<string, SqliteImportPlan>(entries.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var table in entries)
        {
            token.ThrowIfCancellationRequested();
            plans.Add(table.Name, new(table));
        }

        var indexes = new List<(SqliteSchemaEntry Entry, string[] Columns, bool Unique)>();
        foreach (var entry in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (!plans.TryGetValue(entry.TableName, out var plan))
            {
                continue;
            }

            if (!SqliteImportIndex.TryRead(entry, out var columns, out var unique, plan.NonBinary, plan.Info) && indexMode == SqliteIndexImportMode.RequireAll)
            {
                throw new NotSupportedException($"Cannot rebuild SQLite index '{entry.Name}' on '{entry.TableName}'.");
            }

            indexes.Add((entry, columns, unique));
        }

        return (entries, plans, indexes);
    }

    /// <summary>Builds supported indexes before restoring foreign keys.</summary>
    /// <param name="indexes">Preflight results.</param>
    /// <param name="targets">Loaded detached tables.</param>
    /// <param name="token">Cancellation during construction.</param>
    internal static void Apply(List<(SqliteSchemaEntry Entry, string[] Columns, bool Unique)> indexes, Dictionary<string, SqlTable> targets, CancellationToken token)
    {
        foreach (var (entry, columns, unique) in indexes)
        {
            token.ThrowIfCancellationRequested();
            if (columns.Length != 0)
            {
                targets[entry.TableName].AddIndex(entry.Name, columns, unique, token);
            }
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
