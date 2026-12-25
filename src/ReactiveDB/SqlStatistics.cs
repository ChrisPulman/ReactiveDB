// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Collects and publishes exact in-memory optimizer statistics for SQL tables.</summary>
/// <remarks>Statistics are derived metadata. They are never persisted, never change query answers and are absent after reopening a file.</remarks>
internal static class SqlStatistics
{
    /// <summary>Statement keyword.</summary>
    private const string Keyword = "ANALYZE";

    /// <summary>Compares numbers by value and nested lists by content, as grouping does.</summary>
    private static readonly SqlJoinKeys Equality = new([], false);

    /// <summary>Latest published statistics by table schema identity.</summary>
    private static readonly ConditionalWeakTable<SqlLayout, SqlTableStatistics> Published = new();

    /// <summary>Serializes version allocation and publication.</summary>
    private static readonly Lock Gate = new();

    /// <summary>Last allocated statistics version.</summary>
    private static long _version;

    /// <summary>Finds the latest statistics published for a table schema.</summary>
    /// <param name="layout">Table schema identity.</param>
    /// <returns>Statistics, or null before the first successful ANALYZE.</returns>
    internal static SqlTableStatistics? Find(SqlLayout layout) => Published.TryGetValue(layout, out var statistics) ? statistics : null;

    /// <summary>Runs an <c>ANALYZE</c> or <c>ANALYZE table_name</c> statement against a committed snapshot.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="snapshot">Committed catalog to analyze.</param>
    /// <param name="token">Cancels collection before publication.</param>
    /// <returns>Whether the statement was ANALYZE.</returns>
    /// <exception cref="FormatException">The table name is malformed.</exception>
    internal static bool TryAnalyze(string sql, DatabaseSnapshot snapshot, CancellationToken token)
    {
        var text = sql.AsSpan().Trim();
        if (text.EndsWith(';'))
        {
            text = text[..^1].TrimEnd();
        }

        if (!text.StartsWith(Keyword, StringComparison.OrdinalIgnoreCase) || (text.Length > Keyword.Length && !char.IsWhiteSpace(text[Keyword.Length])))
        {
            return false;
        }

        var bound = SqlNameBinder.Bind(text.ToString(), new(snapshot.Definitions, snapshot.SearchPath, snapshot, snapshot.HasTemporary));
        var name = bound.AsSpan()[Keyword.Length..].Trim();
        foreach (var character in name)
        {
            if (!char.IsLetterOrDigit(character) && character != '_' && character != SqlSchemaNames.Separator)
            {
                throw new FormatException("Expected ANALYZE or ANALYZE table_name.");
            }
        }

        Analyze(snapshot, name.IsEmpty ? null : name.ToString(), token);
        return true;
    }

    /// <summary>Collects statistics for one table or every SQL table, then publishes them together.</summary>
    /// <param name="snapshot">Committed catalog.</param>
    /// <param name="name">Table, or null for all SQL tables.</param>
    /// <param name="token">Cancels collection before publication.</param>
    /// <exception cref="KeyNotFoundException">The table does not exist.</exception>
    /// <exception cref="InvalidOperationException">The relation is not a SQL table.</exception>
    internal static void Analyze(DatabaseSnapshot snapshot, string? name, CancellationToken token)
    {
        List<(SqlLayout Layout, SqlTableStatistics Statistics)> collected = [];
        if (name is null)
        {
            foreach (var state in snapshot.Tables.Values)
            {
                if (state is SqlTable table)
                {
                    collected.Add((table.Layout, Collect(table, token)));
                }
            }
        }
        else
        {
            var state = snapshot.Tables.TryGetValue(name, out var found) ? found : throw new KeyNotFoundException($"Unknown table '{name}'.");
            var table = state as SqlTable ?? throw new InvalidOperationException($"ANALYZE requires a SQL table: '{name}'.");
            collected.Add((table.Layout, Collect(table, token)));
        }

        token.ThrowIfCancellationRequested();
        lock (Gate)
        {
            var version = ++_version;
            foreach (var (layout, statistics) in collected)
            {
                if (Find(layout) is not { } current || current.SnapshotVersion <= statistics.SnapshotVersion)
                {
                    Published.AddOrUpdate(layout, statistics with { Version = version });
                }
            }
        }
    }

    /// <summary>Counts rows, nulls, distinct values and index keys in one captured snapshot.</summary>
    /// <param name="table">Captured table.</param>
    /// <param name="token">Collection cancellation.</param>
    /// <returns>Unpublished statistics.</returns>
    private static SqlTableStatistics Collect(SqlTable table, CancellationToken token)
    {
        var snapshot = table.Data.Current;
        var columns = Columns(table.Layout.Columns.Length, snapshot.Rows.Values, token);
        var indexes = Indexes(table, snapshot.Rows.Count, token);
        return new(snapshot.Version, new(snapshot.Rows), snapshot.Rows.Count, columns, indexes);
    }

    /// <summary>Counts nulls and distinct non-null values per column.</summary>
    /// <param name="width">Column count.</param>
    /// <param name="rows">Captured rows.</param>
    /// <param name="token">Collection cancellation.</param>
    /// <returns>Statistics in declaration order.</returns>
    private static SqlColumnStatistics[] Columns(int width, IEnumerable<SqlRecord> rows, CancellationToken token)
    {
        var nulls = new long[width];
        var distinct = new HashSet<object>[width];
        for (var column = 0; column < width; column++)
        {
            distinct[column] =
#if NET11_0_OR_GREATER
                [with(Equality)];
#else
                new(Equality);
#endif
        }

        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            for (var column = 0; column < width; column++)
            {
                if (row.Values[column] is { } value)
                {
                    _ = distinct[column].Add(value);
                }
                else
                {
                    nulls[column]++;
                }
            }
        }

        var columns = new SqlColumnStatistics[width];
        for (var column = 0; column < width; column++)
        {
            columns[column] = new(nulls[column], distinct[column].Count);
        }

        return columns;
    }

    /// <summary>Counts distinct keys and keyed rows per index.</summary>
    /// <param name="table">Captured table.</param>
    /// <param name="rows">Captured row count.</param>
    /// <param name="token">Collection cancellation.</param>
    /// <returns>Statistics by index description.</returns>
    private static ImmutableDictionary<string, SqlIndexStatistics> Indexes(SqlTable table, long rows, CancellationToken token)
    {
        var layout = table.Layout;
        var indexes = ImmutableDictionary.CreateBuilder<string, SqlIndexStatistics>(StringComparer.OrdinalIgnoreCase);
        if (layout.Positions.Length != 0)
        {
            indexes[SqlAccessPath.Describe(layout, SqlIndexScan.PrimaryKey, layout.Positions)] = new(rows, rows);
        }

        foreach (var index in table.Indexes)
        {
            long keys = index.Entries.Count;
            indexes[SqlAccessPath.Describe(layout, index.Name ?? SqlIndexScan.Unique, index.Positions, index)] = new(keys, keys);
        }

        foreach (var lookup in table.Lookups)
        {
            long keyed = 0;
            foreach (var group in lookup.Groups.Values)
            {
                token.ThrowIfCancellationRequested();
                keyed += group.Count;
            }

            indexes[SqlAccessPath.Describe(layout, lookup.Projection.Name!, lookup.Projection.Positions, lookup.Projection)] = new(lookup.Groups.Count, keyed);
        }

        return indexes.ToImmutable();
    }
}
