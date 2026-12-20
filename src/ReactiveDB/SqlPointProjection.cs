// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Projects plain columns when one integral primary key fully resolves a snapshot query.</summary>
internal static class SqlPointProjection
{
    /// <summary>Shares only parsed identifiers and literals while the caller holds the resolved SQL string.</summary>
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

        if (snapshot.Tables.GetValueOrDefault(statement.Table) is not SqlTable table
            || PrimaryKey(table.Layout, statement) is not { } key)
        {
            return null;
        }

        var names = statement.Names;
        var mapping = new Dictionary<string, Func<SqlRecord, object?>>(names.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (!table.Layout.Selectors.TryGetValue(name, out var selector))
            {
                return null;
            }

            mapping[name] = selector;
        }

        return Project(table.Data.Current.Rows, key, new(names, mapping), token);
    }

    /// <summary>Requires the declared integral key and exact SQL conversion.</summary>
    /// <param name="layout">Target schema.</param>
    /// <param name="statement">Complete equality query.</param>
    /// <returns>Converted key or null to defer to the general planner.</returns>
    private static object? PrimaryKey(SqlLayout layout, Statement statement)
    {
        if (layout.Positions is not [var position])
        {
            return null;
        }

        var column = layout.Columns[position];
        return statement.Key.Equals(column.Name, StringComparison.OrdinalIgnoreCase)
            && (column.Stores("BIGINT") || column.Stores("INTEGER"))
            ? column.Probe(statement.Number)
            : null;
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
    private sealed record Statement(string Table, string Key, long Number, string[] Names);
}
