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
    internal static async ValueTask<(SqliteSchemaEntry[] Entries, Dictionary<string, SqliteImportPlan> Plans, List<IndexPlan> Indexes)> PlanAsync(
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

        var indexes = new List<IndexPlan>();
        foreach (var entry in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (!plans.TryGetValue(entry.TableName, out var plan))
            {
                continue;
            }

            if (!SqliteImportIndex.TryPlan(entry, out var columns, out var unique, out var guard, plan.NonBinary, plan.Info) && indexMode == SqliteIndexImportMode.RequireAll)
            {
                throw new NotSupportedException($"Cannot rebuild SQLite index '{entry.Name}' on '{entry.TableName}'.");
            }

            indexes.Add(new(entry, columns, unique, guard));
        }

        return (entries, plans, indexes);
    }

    /// <summary>Builds supported indexes before restoring foreign keys.</summary>
    /// <param name="indexes">Preflight results.</param>
    /// <param name="targets">Loaded detached tables.</param>
    /// <param name="token">Cancellation during construction.</param>
    /// <param name="indexMode">Policy for predicates incompatible with observed storage.</param>
    /// <exception cref="NotSupportedException">A required integer predicate cannot be represented.</exception>
    internal static void Apply(List<IndexPlan> indexes, Dictionary<string, SqlTable> targets, CancellationToken token, SqliteIndexImportMode indexMode = SqliteIndexImportMode.Supported)
    {
        foreach (var (entry, columns, unique, guard) in indexes)
        {
            token.ThrowIfCancellationRequested();
            if (columns.Length == 0)
            {
                continue;
            }

            var table = targets[entry.TableName];
            if (guard?.Integer is not null && !guard.Supports(table.Layout.Columns[table.Layout.Selectors.IndexOf(guard.Column)]))
            {
                if (indexMode == SqliteIndexImportMode.RequireAll)
                {
                    throw new NotSupportedException($"Cannot reproduce the integer predicate of SQLite index '{entry.Name}' with observed storage.");
                }

                continue;
            }

            if (!SqliteTextIndexTerm.Supports(columns, table))
            {
                if (indexMode == SqliteIndexImportMode.RequireAll)
                {
                    throw new NotSupportedException($"Cannot reproduce SQLite text expression index '{entry.Name}' with observed storage.");
                }

                continue;
            }

            table.AddIndex(entry.Name, columns, unique, token, guard);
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

    /// <summary>Validated fields and optional predicate for a selected source index.</summary>
    /// <param name="Entry">Source catalog entry.</param>
    /// <param name="Columns">Target key fields.</param>
    /// <param name="Unique">Whether complete included keys must be unique.</param>
    /// <param name="Guard">Optional membership condition.</param>
    internal readonly record struct IndexPlan(SqliteSchemaEntry Entry, string[] Columns, bool Unique, SqlIndexGuard? Guard);
}
