// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Projects plain columns when one integral primary key fully resolves a snapshot query.</summary>
internal static partial class SqlPointProjection
{
    /// <summary>Shares parsed syntax and weak schema bindings while the caller holds the resolved SQL string.</summary>
    private static readonly ConditionalWeakTable<string, Statement> Statements = new();

    /// <summary>Matches an entire direct projection without modifiers, expressions or additional clauses.</summary>
    private static readonly Regex Direct = new(
        @"\A\s*SELECT\s+(?<columns>[a-z_]\w*(?:\s*,\s*[a-z_]\w*)*)\s+FROM\s+(?<table>\w+)\s+WHERE\s+(?<key>[a-z_]\w*)\s*=\s*(?<value>[+-]?[0-9]+)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes a point read after name resolution and before general catalog planning.</summary>
    /// <param name="snapshot">Captured catalog.</param>
    /// <param name="sql">Resolved SQL.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Deferred projected rows, or null for ordinary planning.</returns>
    internal static IAsyncEnumerable<Row>? Bind(DatabaseSnapshot snapshot, string sql, CancellationToken token)
    {
        if (!sql.Contains('=') || SqlExplain.IsCapturing)
        {
            return null;
        }

        if (!Statements.TryGetValue(sql, out var statement))
        {
            var match = Direct.Match(sql);
            if (!match.Success || !long.TryParse(match.Groups["value"].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
            {
                return null;
            }

            statement = new(match.Groups["table"].Value, match.Groups["key"].Value, number, match.Groups["columns"].Value.Split(',', StringSplitOptions.TrimEntries));
            _ = Statements.TryAdd(sql, statement);
        }

        if (snapshot.Tables.GetValueOrDefault(statement.Table) is not SqlTable table)
        {
            return null;
        }

        if (!statement.Bindings.TryGetValue(table.Layout, out var binding))
        {
            binding = statement.Bindings.GetValue(table.Layout, statement.CreateBinding);
        }

        return binding.Key is { } key ? Project(table.Data.Current.Rows, key, binding.Projector, token) : null;
    }

    /// <summary>Performs one lookup on the pinned table version at enumeration time.</summary>
    /// <param name="rows">Captured primary index.</param>
    /// <param name="key">Typed primary key.</param>
    /// <param name="projector">Bound readers.</param>
    /// <param name="token">Combined cancellation signal.</param>
    /// <returns>Zero or one projected row.</returns>
    private static async IAsyncEnumerable<Row> Project(
        System.Collections.Immutable.ImmutableDictionary<object, SqlRecord> rows,
        object key,
        SqlRowProjector<SqlRecord> projector,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (rows.TryGetValue(key, out var row))
        {
            yield return projector.ProjectScan(row, null);
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>Parsed point syntax independent of any catalog or table version.</summary>
    /// <param name="Table">Resolved table identifier.</param>
    /// <param name="Key">Equality column.</param>
    /// <param name="Number">Integral literal.</param>
    /// <param name="Names">Ordered output identifiers.</param>
    private sealed record Statement(string Table, string Key, long Number, string[] Names)
    {
        /// <summary>Gets bindings scoped to weak schema identities, independent of snapshots.</summary>
        internal ConditionalWeakTable<SqlLayout, Binding> Bindings { get; } = new();

        /// <summary>Binds validated readers and a typed key without retaining table data.</summary>
        /// <param name="layout">Target schema identity.</param>
        /// <returns>A reusable binding, including an invalid-key sentinel for ordinary planning.</returns>
        internal Binding CreateBinding(SqlLayout layout)
        {
            if (PrimaryKey(layout) is not { } key)
            {
                return new(null, default);
            }

            var names = Names;
            var mapping = new Dictionary<string, Func<SqlRecord, object?>>(names.Length, StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                if (!layout.Selectors.TryGetValue(name, out var selector))
                {
                    return new(null, default);
                }

                mapping[name] = selector;
            }

            return new(key, new(names, mapping));
        }

        /// <summary>Requires the declared integral key and exact SQL conversion.</summary>
        /// <param name="layout">Target schema.</param>
        /// <returns>Converted key or null to defer to the general planner.</returns>
        private object? PrimaryKey(SqlLayout layout)
        {
            if (layout.Positions is not [var position])
            {
                return null;
            }

            var column = layout.Columns[position];
            return Key.Equals(column.Name, StringComparison.OrdinalIgnoreCase)
                && (column.Stores("BIGINT") || column.Stores("INTEGER"))
                ? column.Probe(Number)
                : null;
        }
    }

    /// <summary>Immutable schema readers and converted key; a null key requests ordinary planning.</summary>
    /// <param name="Key">Validated typed key, or null for fallback.</param>
    /// <param name="Projector">Readers shared across queries using the same schema.</param>
    private sealed record Binding(object? Key, SqlRowProjector<SqlRecord> Projector);
}
