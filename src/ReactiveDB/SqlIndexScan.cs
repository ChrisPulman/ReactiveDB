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

    /// <summary>Cached constant-list syntax.</summary>
    private static readonly Regex ListPredicate = new(
        @"\A\s*(?:\w+\.)?(?<column>\w+)\s+IN\s*\(\s*(?<list>(?:(?:'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|TRUE|FALSE|NULL)\s*,\s*)*(?:'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|TRUE|FALSE|NULL))\s*\)\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Cached constant-list syntax.</summary>
    private static readonly Regex ListLiteral = new(
        @"'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|TRUE|FALSE|NULL",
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
        return filter.Success && !SqlSampling.Requested(statement) && table.HasIndexes && ReadList(table, filter.Value, token) is { } candidates
            ? candidates
            : ReadEquality(table, statement, token);
    }

    /// <summary>Reads equality index candidates.</summary>
    /// <param name="table">Captured table.</param>
    /// <param name="statement">Query statement.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Candidate rows.</returns>
    private static IAsyncEnumerable<SqlRecord> ReadEquality(SqlTable table, Match statement, CancellationToken token)
    {
        var filter = statement.Groups["filter"];
        var snapshot = table.Data.Current;
        if (filter.Success && !SqlSampling.Requested(statement) && table.HasIndexes
            && Bind(table.Layout, filter.Value) is { } terms && ReadIndexedEquality(table, snapshot.Rows, terms, token) is { } candidates)
        {
            return candidates;
        }

        SqlExplain.Scan("sequential", snapshot.Rows.Count);
        return snapshot.ReadAsync(token);
    }

    /// <summary>Reads exact equality candidates when a usable index exists.</summary>
    /// <param name="table">Captured table.</param>
    /// <param name="rows">Captured rows.</param>
    /// <param name="terms">Bound equality conditions.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Indexed candidates or null.</returns>
    private static IAsyncEnumerable<SqlRecord>? ReadIndexedEquality(SqlTable table, Records rows, Dictionary<int, object> terms, CancellationToken token)
    {
        if (Key(terms, table.Layout.Positions) is { } primary)
        {
            if (SqlExplain.IsCapturing)
            {
                SqlExplain.Scan("primary index", rows.ContainsKey(primary) ? 1 : 0);
            }

            return SingleAsync(rows, primary, token);
        }

        foreach (var index in table.Indexes)
        {
            if (Key(terms, index.Positions) is not { } unique)
            {
                continue;
            }

            var found = index.Entries.TryGetValue(unique, out var identity);
            SqlExplain.Scan("unique index", found ? 1 : 0);
            return SingleAsync(rows, identity, token);
        }

        foreach (var lookup in table.Lookups)
        {
            if (Key(terms, lookup.Projection.Positions) is not { } group)
            {
                continue;
            }

            var identities = lookup.Groups.GetValueOrDefault(group, ImmutableHashSet<object>.Empty);
            SqlExplain.Scan("lookup index", identities.Count);
            return GroupAsync(rows, identities, token);
        }

        return null;
    }

    /// <summary>Reads exact single-column constant-list probes, leaving predicate evaluation intact.</summary>
    /// <param name="table">Captured table.</param>
    /// <param name="text">Complete predicate.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Indexed candidates, or null for unsupported predicates.</returns>
    private static IAsyncEnumerable<SqlRecord>? ReadList(SqlTable table, string text, CancellationToken token)
    {
        var match = ListPredicate.Match(text);
        if (!match.Success)
        {
            return null;
        }

        var offset = table.Layout.Selectors.IndexOf(match.Groups["column"].Value);
        if (offset < 0)
        {
            return null;
        }

        var keys = ListKeys(table.Layout, offset, match.Groups["list"].Value);
        return keys is null ? null : ListOwners(table, offset, keys, token);
    }

    /// <summary>Resolves owners of single-column probe keys.</summary>
    /// <param name="table">Captured table.</param>
    /// <param name="offset">Column position.</param>
    /// <param name="keys">Typed probe keys.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Candidate stream or null.</returns>
    private static IAsyncEnumerable<SqlRecord>? ListOwners(SqlTable table, int offset, HashSet<object> keys, CancellationToken token)
    {
        var owners = ImmutableHashSet.CreateBuilder<object>();
        var rows = table.Data.Current.Rows;
        if (table.Layout.Positions.Length == 1 && table.Layout.Positions[0] == offset)
        {
            owners.UnionWith(keys);
            RecordPrimaryList(rows, keys, token);
        }
        else if (Array.Find(table.Indexes, index => index.Positions.Length == 1 && index.Positions[0] == offset) is { } index)
        {
            foreach (var key in keys)
            {
                if (index.Entries.TryGetValue(key, out var identity))
                {
                    _ = owners.Add(identity);
                }
            }

            SqlExplain.Scan("unique index IN", owners.Count);
        }
        else if (Array.Find(table.Lookups, lookup => lookup.Projection.Positions.Length == 1 && lookup.Projection.Positions[0] == offset) is { } lookup)
        {
            return ReadLookupList(rows, lookup.Groups, keys, token);
        }
        else
        {
            return null;
        }

        return GroupAsync(rows, owners.ToImmutable(), token);
    }

    /// <summary>Counts only primary keys present in the captured rows for EXPLAIN.</summary>
    /// <param name="rows">Captured rows.</param>
    /// <param name="keys">Distinct probe keys.</param>
    /// <param name="token">Scan cancellation.</param>
    private static void RecordPrimaryList(Records rows, HashSet<object> keys, CancellationToken token)
    {
        if (!SqlExplain.IsCapturing)
        {
            return;
        }

        var candidates = 0;
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            candidates += rows.ContainsKey(key) ? 1 : 0;
        }

        SqlExplain.Scan("primary index IN", candidates);
    }

    /// <summary>Reads one group directly or streams multiple disjoint groups.</summary>
    /// <param name="rows">Captured rows.</param>
    /// <param name="groups">Captured owner groups.</param>
    /// <param name="keys">Distinct probe keys.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Matching rows.</returns>
    private static IAsyncEnumerable<SqlRecord> ReadLookupList(
        Records rows,
        ImmutableDictionary<object, ImmutableHashSet<object>> groups,
        HashSet<object> keys,
        CancellationToken token)
    {
        if (keys.Count == 1)
        {
            using var probe = keys.GetEnumerator();
            _ = probe.MoveNext();
            var group = groups.GetValueOrDefault(probe.Current, ImmutableHashSet<object>.Empty);
            SqlExplain.Scan("lookup index IN", group.Count);
            return GroupAsync(rows, group, token);
        }

        if (SqlExplain.IsCapturing)
        {
            var candidates = 0;
            foreach (var key in keys)
            {
                token.ThrowIfCancellationRequested();
                candidates += groups.GetValueOrDefault(key, ImmutableHashSet<object>.Empty).Count;
            }

            SqlExplain.Scan("lookup index IN", candidates);
        }

        return LookupOwners(rows, groups, keys, token).ToAsyncEnumerable();
    }

    /// <summary>Streams disjoint captured lookup groups without materializing their union.</summary>
    /// <param name="rows">Captured rows.</param>
    /// <param name="groups">Captured owner groups.</param>
    /// <param name="keys">Distinct typed keys.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Matching rows.</returns>
    private static IEnumerable<SqlRecord> LookupOwners(
        Records rows,
        ImmutableDictionary<object, ImmutableHashSet<object>> groups,
        HashSet<object> keys,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            if (groups.TryGetValue(key, out var group))
            {
                foreach (var identity in group)
                {
                    token.ThrowIfCancellationRequested();
                    yield return rows[identity];
                }
            }
        }
    }

    /// <summary>Converts non-null list constants to index keys.</summary>
    /// <param name="layout">Column layout.</param>
    /// <param name="offset">Column offset.</param>
    /// <param name="text">Constant list.</param>
    /// <returns>Keys or null for incompatible constants.</returns>
    private static HashSet<object>? ListKeys(SqlLayout layout, int offset, string text)
    {
        var keys = new HashSet<object>();
        var literals = ListLiteral.Matches(text);
        for (var index = 0; index < literals.Count; index++)
        {
            var literal = literals[index];
            if (SqlConstants.ConvertLiteral(literal.ValueSpan) is not { } constant)
            {
                continue;
            }

            if (layout.Columns[offset].Probe(constant) is not { } key)
            {
                return null;
            }

            _ = keys.Add(key);
        }

        return keys;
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
        var scanned = 0;
        foreach (var identity in identities)
        {
            token.ThrowIfCancellationRequested();
            if (AsyncWork.Scanned(ref scanned))
            {
                await AsyncWork.Yield();
                token.ThrowIfCancellationRequested();
            }

            if (rows.TryGetValue(identity, out var row))
            {
                yield return row;
            }
        }
    }
}
