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
            var match = Direct.Match(sql.TrimEnd());
            if (!match.Success || !long.TryParse(match.Groups["value"].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
            {
                return null;
            }

            statement = new(match.Groups["table"].Value, match.Groups["key"].Value, number, match.Groups["columns"].Value.Split(',', StringSplitOptions.TrimEntries));
            _ = Statements.TryAdd(sql, statement);
        }

        return Lookup(snapshot, sql, statement, token);
    }

    /// <summary>Reuses validated, bounded point syntax only when no session name rewrite or tracing is required.</summary>
    /// <param name="snapshot">Current captured catalog.</param>
    /// <param name="sql">Unchanged input text.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>A direct projection, or null when general binding is needed.</returns>
    internal static IAsyncEnumerable<Row>? Reuse(DatabaseSnapshot snapshot, string sql, CancellationToken token)
    {
        if (sql.Length > SqlComments.MaximumDepth || QueryMetrics.Enabled || SqlExplain.IsCapturing || !Statements.TryGetValue(sql, out var statement))
        {
            return null;
        }

        var path = snapshot.SearchPath;
        if (statement.Points.TryGetValue(snapshot, out var point) && ReferenceEquals(path, point.Path))
        {
            return new Projection(point.Table.Data.Current.Rows, point.Binding, token) { Source = sql };
        }

        var scope = new SqlNameScope(snapshot.Definitions, path, snapshot, snapshot.HasTemporary);
        return scope.Active ? null : Lookup(snapshot, sql, statement, token, path);
    }

    /// <summary>Point cursors handle their only deferred failure, cancellation, without allocating another cursor.</summary>
    /// <param name="source">Caller text.</param>
    /// <param name="rows">Bound snapshot query.</param>
    /// <returns>Rows with source diagnostics.</returns>
    internal static IAsyncEnumerable<Row> WithDiagnostics(string source, IAsyncEnumerable<Row> rows)
    {
        if (rows is Projection point)
        {
            point.Source = source;
            return point;
        }

        return new SqlDiagnosticRows(source, rows);
    }

    /// <summary>Checks the current schema and captures the current index on every call.</summary>
    /// <param name="snapshot">Captured catalog.</param>
    /// <param name="sql">Statement text.</param>
    /// <param name="statement">Parsed syntax.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <param name="path">Validated default lookup path on repeated execution.</param>
    /// <returns>Bound point projection, or null on a schema mismatch.</returns>
    private static Projection? Lookup(DatabaseSnapshot snapshot, string sql, Statement statement, CancellationToken token, string[]? path = null)
    {
        if (snapshot.Tables.GetValueOrDefault(statement.Table) is not SqlTable table)
        {
            return null;
        }

        if (!statement.Bindings.TryGetValue(table.Layout, out var binding))
        {
            binding = statement.Bindings.GetValue(table.Layout, statement.CreateBinding);
        }

        if (binding.Key is null)
        {
            return null;
        }

        if (path is not null)
        {
            _ = statement.Points.TryAdd(snapshot, new(path, table, binding));
        }

        return new(table.Data.Current.Rows, binding, token) { Source = sql };
    }

    /// <summary>Retains the pinned index and creates independent deferred lookup cursors.</summary>
    /// <param name="rows">Captured primary index.</param>
    /// <param name="binding">Validated key and readers.</param>
    /// <param name="token">Statement cancellation signal.</param>
    /// <param name="initialState">Unclaimed for a query, claimed for an additional cursor.</param>
    private sealed class Projection(
        System.Collections.Immutable.ImmutableDictionary<object, SqlRecord> rows,
        Binding binding,
        CancellationToken token,
        int initialState = 0) : IAsyncEnumerable<Row>, IAsyncEnumerator<Row>
    {
        /// <summary>State after completion or disposal.</summary>
        private const int Finished = 2;

        /// <summary>Transitions from unclaimed to claimed to finished without reuse.</summary>
        private int _state = initialState;

        /// <summary>Consumer cancellation is local to each cursor.</summary>
        private CancellationToken _enumerationToken;

        /// <inheritdoc/>
        public Row Current { get; private set; } = null!;

        /// <summary>Gets or sets the original source before publishing the cursor.</summary>
        internal string? Source { get; set; }

        /// <inheritdoc/>
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            var cursor = Interlocked.CompareExchange(ref _state, 1, 0) == 0
                ? this
                : new Projection(rows, binding, token, 1) { Source = Source };
            cursor._enumerationToken = cancellationToken;
            return cursor;
        }

        /// <inheritdoc/>
        public ValueTask<bool> MoveNextAsync()
        {
            if (Interlocked.Exchange(ref _state, Finished) != 1)
            {
                return new(false);
            }

            if (token.IsCancellationRequested)
            {
                return SqlDiagnosticRows.CompleteAsync(ValueTask.FromCanceled<bool>(token), Source);
            }

            if (_enumerationToken.IsCancellationRequested)
            {
                return SqlDiagnosticRows.CompleteAsync(ValueTask.FromCanceled<bool>(_enumerationToken), Source);
            }

            if (!rows.TryGetValue(binding.Key!, out var row))
            {
                return new(false);
            }

            Current = binding.Projector.ProjectScan(row, null);
            return new(true);
        }

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            Volatile.Write(ref _state, Finished);
            _enumerationToken = default;
            Current = null!;
            return default;
        }
    }

    /// <summary>Parsed point syntax independent of any catalog or table version.</summary>
    /// <param name="Table">Resolved table identifier.</param>
    /// <param name="Key">Equality column.</param>
    /// <param name="Number">Integral literal.</param>
    /// <param name="Names">Ordered output identifiers.</param>
    private sealed record Statement(string Table, string Key, long Number, string[] Names)
    {
        /// <summary>Gets point bindings tied to the lifetime of each immutable snapshot.</summary>
        internal ConditionalWeakTable<DatabaseSnapshot, Point> Points { get; } = new();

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

    /// <summary>Validated layout and table for one snapshot and search path.</summary>
    /// <param name="Path">Search path identity.</param>
    /// <param name="Table">Captured table.</param>
    /// <param name="Binding">Key and selectors.</param>
    private sealed record Point(string[] Path, SqlTable Table, Binding Binding);

    /// <summary>Immutable schema readers and converted key; a null key requests ordinary planning.</summary>
    /// <param name="Key">Validated typed key, or null for fallback.</param>
    /// <param name="Projector">Readers shared across queries using the same schema.</param>
    private sealed record Binding(object? Key, SqlRowProjector<SqlRecord> Projector);
}
