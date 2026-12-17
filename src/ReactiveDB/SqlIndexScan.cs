// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Restricts a scan to indexed equality candidates while retaining ordinary SQL predicate evaluation.</summary>
internal static class SqlIndexScan
{
    /// <summary>One exact equality followed by another conjunct or the end of the predicate.</summary>
    private static readonly Regex Equality = new(
        @"\A\s*(?:\w+\.)?(?<column>\w+)\s*=\s*(?<literal>'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|TRUE|FALSE)\s*(?:\z|AND\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Selects a primary, unique or grouped lookup for a fully constrained key.</summary>
    /// <param name="table">Captured table version.</param>
    /// <param name="statement">Query containing the predicate.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Matching candidates or a full scan.</returns>
    internal static IAsyncEnumerable<SqlRecord> Read(SqlTable table, Match statement, CancellationToken token)
    {
        var filter = statement.Groups["filter"];
        if (!filter.Success || SqlSampling.Requested(statement) || !table.HasIndexes || Bind(table.Layout, filter.Value) is not { } terms)
        {
            SqlExplain.Record("scan", "sequential");
            return table.Data.ReadAsync(token);
        }

        var rows = table.Data.Current.Rows;
        if (Key(terms, table.Layout.Positions) is { } primary)
        {
            SqlExplain.Record("scan", "primary index");
            return SingleAsync(rows, primary, token);
        }

        foreach (var index in table.Indexes)
        {
            if (Key(terms, index.Positions) is not { } unique)
            {
                continue;
            }

            _ = index.Entries.TryGetValue(unique, out var identity);
            SqlExplain.Record("scan", "unique index");
            return SingleAsync(rows, identity, token);
        }

        foreach (var lookup in table.Lookups)
        {
            if (Key(terms, lookup.Projection.Positions) is not { } group)
            {
                continue;
            }

            SqlExplain.Record("scan", "lookup index");
            return GroupAsync(rows, lookup.Groups.GetValueOrDefault(group, ImmutableHashSet<object>.Empty), token);
        }

        SqlExplain.Record("scan", "sequential");
        return table.Data.ReadAsync(token);
    }

    /// <summary>Resolves typed constants only for simple conjunctions.</summary>
    /// <param name="layout">Column bindings.</param>
    /// <param name="text">Unconsumed predicate.</param>
    /// <returns>Indexed values by column offset or null to scan normally.</returns>
    private static Dictionary<int, object>? Bind(SqlLayout layout, string text)
    {
        var terms = new Dictionary<int, object>();
        do
        {
            var match = Equality.Match(text);
            if (!match.Success)
            {
                return null;
            }

            var offset = layout.Selectors.IndexOf(match.Groups["column"].Value);
            if (offset < 0 || layout.Columns[offset].Probe(SqlConstants.ConvertLiteral(match.Groups["literal"].ValueSpan)!) is not { } value || !terms.TryAdd(offset, value))
            {
                return null;
            }

            text = text[match.Length..];
        }
        while (text.Length != 0);

        return terms;
    }

    /// <summary>Constructs an exact key in index order.</summary>
    /// <param name="terms">Converted values.</param>
    /// <param name="positions">Ordered column positions.</param>
    /// <returns>Lookup key or null if the terms do not match.</returns>
    private static object? Key(Dictionary<int, object> terms, int[] positions)
    {
        if (positions.Length != terms.Count)
        {
            return null;
        }

        if (positions.Length == 1)
        {
            return terms.GetValueOrDefault(positions[0]);
        }

        var parts = new object?[positions.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            if (!terms.TryGetValue(positions[index], out parts[index]))
            {
                return null;
            }
        }

        return new SqlCompositeKey(parts);
    }

    /// <summary>Reads at most one owner from a captured primary index.</summary>
    /// <param name="rows">Snapshot rows.</param>
    /// <param name="identity">Owner or missing key.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Candidate row stream.</returns>
    private static async IAsyncEnumerable<SqlRecord> SingleAsync(Records rows, object? identity, [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (identity is not null && rows.TryGetValue(identity, out var row))
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>Reads the captured members of a secondary key.</summary>
    /// <param name="rows">Snapshot rows.</param>
    /// <param name="identities">Non-null key owners.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Candidate row stream.</returns>
    private static async IAsyncEnumerable<SqlRecord> GroupAsync(Records rows, ImmutableHashSet<object> identities, [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        foreach (var identity in identities)
        {
            token.ThrowIfCancellationRequested();
            yield return rows[identity];
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }
}
