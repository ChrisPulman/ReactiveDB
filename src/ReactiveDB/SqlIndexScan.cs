// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Restricts a scan to the smallest exact indexed candidate set while retaining ordinary SQL predicate evaluation.</summary>
internal static class SqlIndexScan
{
    /// <summary>Description of the declared primary key.</summary>
    internal const string PrimaryKey = "PRIMARY KEY";

    /// <summary>Description of an unnamed unique constraint.</summary>
    internal const string Unique = "UNIQUE";

    /// <summary>Selects a primary, unique or grouped lookup for a fully constrained key, or a constant-list probe.</summary>
    /// <param name="table">Captured table version.</param>
    /// <param name="statement">Query containing the predicate.</param>
    /// <param name="token">Query cancellation.</param>
    /// <param name="pointLookup">Whether an exact index lookup has at most one candidate.</param>
    /// <returns>Matching candidates or a full scan.</returns>
    internal static IAsyncEnumerable<SqlRecord> Read(SqlTable table, Match statement, CancellationToken token, out bool pointLookup)
    {
        var filter = statement.Groups["filter"];
        var snapshot = table.Data.Current;
        var rows = snapshot.Rows;
        var statistics = SqlExplain.IsCapturing ? SqlStatistics.Find(table.Layout) : null;
        var terms = filter.Success && !SqlSampling.Requested(statement) && (table.HasIndexes || table.Methods.Length != 0 || statistics is not null)
            ? SqlPredicateTerms.Bind(table.Layout, SqlProjection.Source(statement, false), filter.Value)
            : null;
        var paths = Paths(table, rows, terms, token);
        var best = Best(paths);
        if (SqlExplain.IsCapturing)
        {
            Explain(table.Layout, rows, (filter.Success, terms), (paths, best), statistics);
        }

        pointLookup = best is { Candidates: <= 1 };
        return best is null ? snapshot.ReadAsync(token) : best.Read(rows, token);
    }

    /// <summary>Chooses the path with the fewest exact candidates, keeping the earliest on ties.</summary>
    /// <param name="paths">Usable paths.</param>
    /// <returns>The chosen path, or null for a sequential scan.</returns>
    private static SqlAccessPath? Best(List<SqlAccessPath> paths)
    {
        SqlAccessPath? best = null;
        foreach (var path in paths)
        {
            if (best is null || path.Candidates < best.Candidates)
            {
                best = path;
            }
        }

        return best;
    }

    /// <summary>Lists every exact access path usable by the recognized conjuncts.</summary>
    /// <param name="table">Captured table.</param>
    /// <param name="rows">Captured rows.</param>
    /// <param name="terms">Recognized conjuncts, or null when none can narrow the scan.</param>
    /// <param name="token">Planning cancellation.</param>
    /// <returns>Candidate paths in preference order for equal candidate counts.</returns>
    private static List<SqlAccessPath> Paths(SqlTable table, Records rows, SqlPredicateTerm[]? terms, CancellationToken token)
    {
        List<SqlAccessPath> paths = [];
        if (terms is null)
        {
            return paths;
        }

        var equalities = new Dictionary<(int Offset, string? Function), SqlPredicateTerm>();
        foreach (var term in terms)
        {
            if (term.Kind == SqlPredicateKind.Equality)
            {
                _ = equalities.TryAdd((term.Offset, term.Function), term);
            }
        }

        AddEqualities(table, rows, equalities, paths, terms);
        foreach (var term in terms)
        {
            if (term.Kind != SqlPredicateKind.List)
            {
                continue;
            }

            AddPrimaryList(table.Layout.Positions, rows, term, paths, token);
            AddUniqueLists(table.Indexes, term, paths, terms);
            AddLookupLists(table.Lookups, term, paths, terms, token);
        }

        return paths;
    }

    /// <summary>Adds fully constrained equality keys.</summary>
    /// <param name="table">Captured table.</param>
    /// <param name="rows">Captured rows.</param>
    /// <param name="equalities">First equality per column.</param>
    /// <param name="paths">Destination.</param>
    /// <param name="terms">All recognized query conjuncts.</param>
    private static void AddEqualities(SqlTable table, Records rows, Dictionary<(int Offset, string? Function), SqlPredicateTerm> equalities, List<SqlAccessPath> paths, SqlPredicateTerm[] terms)
    {
        var positions = table.Layout.Positions;
        if (Key(equalities, positions) is { } primary)
        {
            var candidates = rows.ContainsKey(primary) ? 1 : 0;
            paths.Add(new("primary index", PrimaryKey, positions, candidates, 1, Consumed(equalities, positions), (source, cancel) => SingleAsync(source, primary, cancel)));
        }

        foreach (var index in table.Indexes)
        {
            if (index.Covers(terms) && Key(equalities, index.Positions, index.Functions) is { } unique)
            {
                var candidates = index.Entries.TryGetValue(unique, out var identity) ? 1 : 0;
                var consumed = Consumed(equalities, index.Positions, index.Functions);
                paths.Add(new("unique index", index.Name ?? Unique, index.Positions, candidates, 1, consumed, (source, cancel) => SingleAsync(source, identity, cancel), index));
            }
        }

        AddLookupEqualities(table.Lookups, equalities, paths, terms);
        AddCollatedEqualities(table.Methods, equalities, paths);
    }

    /// <summary>Adds eligible nonunique equality probes.</summary>
    /// <param name="lookups">Lookup indexes.</param>
    /// <param name="equalities">First equality per column.</param>
    /// <param name="paths">Destination.</param>
    /// <param name="terms">Recognized query conjuncts.</param>
    private static void AddLookupEqualities(SqlLookupIndex[] lookups, Dictionary<(int Offset, string? Function), SqlPredicateTerm> equalities, List<SqlAccessPath> paths, SqlPredicateTerm[] terms)
    {
        foreach (var lookup in lookups)
        {
            var key = lookup.Projection.Positions;
            if (!lookup.Projection.Covers(terms) || Key(equalities, key, lookup.Projection.Functions) is not { } group)
            {
                continue;
            }

            var identities = lookup.Groups.GetValueOrDefault(group, ImmutableHashSet<object>.Empty);
            var consumed = Consumed(equalities, key, lookup.Projection.Functions);
            paths.Add(new("lookup index", lookup.Projection.Name!, key, identities.Count, 1, consumed, (source, cancel) => GroupAsync(source, identities, cancel), lookup.Projection));
        }
    }

    /// <summary>Adds the current collated indexes that match an equality.</summary>
    /// <param name="methods">Spatial, vector and collated indexes.</param>
    /// <param name="equalities">Equality terms by column and function.</param>
    /// <param name="paths">Destination.</param>
    private static void AddCollatedEqualities(SqlMethodIndex[] methods, Dictionary<(int Offset, string? Function), SqlPredicateTerm> equalities, List<SqlAccessPath> paths)
    {
        foreach (var method in methods)
        {
            if (method is not SqlCollatedIndex index || !equalities.TryGetValue((index.Position, index.Function), out var term))
            {
                continue;
            }

            if (index.Definition.Stale)
            {
                SqlExplain.Field("scan_rejected", $"collated index {index.Describe()}: requires REINDEX");
                continue;
            }

            var identities = index.Find((string)term.Key!);
            paths.Add(new("collated index", index.Definition.Name, [index.Position], identities.Count, 1, [term], (source, cancel) => GroupAsync(source, identities, cancel)));
        }
    }

    /// <summary>Adds a single-column primary key constant-list probe.</summary>
    /// <param name="positions">Primary key columns.</param>
    /// <param name="rows">Captured rows.</param>
    /// <param name="term">Membership conjunct.</param>
    /// <param name="paths">Destination.</param>
    /// <param name="token">Planning cancellation.</param>
    private static void AddPrimaryList(int[] positions, Records rows, SqlPredicateTerm term, List<SqlAccessPath> paths, CancellationToken token)
    {
        if (positions is not [var position] || position != term.Offset)
        {
            return;
        }

        var keys = term.Keys!;
        var candidates = 0;
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            candidates += rows.ContainsKey(key) ? 1 : 0;
        }

        var owners = keys.ToImmutableHashSet();
        paths.Add(new("primary index IN", PrimaryKey, positions, candidates, keys.Count, [term], (source, cancel) => GroupAsync(source, owners, cancel)));
    }

    /// <summary>Adds single-column unique constant-list probes.</summary>
    /// <param name="indexes">Unique indexes.</param>
    /// <param name="term">Membership conjunct.</param>
    /// <param name="paths">Destination.</param>
    /// <param name="terms">All recognized query conjuncts.</param>
    private static void AddUniqueLists(SqlUniqueIndex[] indexes, SqlPredicateTerm term, List<SqlAccessPath> paths, SqlPredicateTerm[] terms)
    {
        foreach (var index in indexes)
        {
            if (index.Functions is not null || index.Positions is not [var position] || position != term.Offset || !index.Covers(terms))
            {
                continue;
            }

            var owners = ImmutableHashSet.CreateBuilder<object>();
            foreach (var key in term.Keys!)
            {
                if (index.Entries.TryGetValue(key, out var identity))
                {
                    _ = owners.Add(identity);
                }
            }

            var found = owners.ToImmutable();
            paths.Add(new("unique index IN", index.Name ?? Unique, index.Positions, found.Count, term.Keys!.Count, [term], (source, cancel) => GroupAsync(source, found, cancel)));
        }
    }

    /// <summary>Adds single-column grouped constant-list probes.</summary>
    /// <param name="lookups">Lookup indexes.</param>
    /// <param name="term">Membership conjunct.</param>
    /// <param name="paths">Destination.</param>
    /// <param name="terms">All recognized query conjuncts.</param>
    /// <param name="token">Planning cancellation.</param>
    private static void AddLookupLists(SqlLookupIndex[] lookups, SqlPredicateTerm term, List<SqlAccessPath> paths, SqlPredicateTerm[] terms, CancellationToken token)
    {
        foreach (var lookup in lookups)
        {
            var positions = lookup.Projection.Positions;
            if (lookup.Projection.Functions is not null || positions is not [var position] || position != term.Offset || !lookup.Projection.Covers(terms))
            {
                continue;
            }

            var groups = lookup.Groups;
            var keys = term.Keys!;
            var candidates = 0;
            foreach (var key in keys)
            {
                token.ThrowIfCancellationRequested();
                candidates += groups.GetValueOrDefault(key, ImmutableHashSet<object>.Empty).Count;
            }

            paths.Add(new("lookup index IN", lookup.Projection.Name!, positions, candidates, keys.Count, [term], (source, cancel) => ReadLookupList(source, groups, keys, cancel)));
        }
    }

    /// <summary>Reports access-path choice, estimates and statistics.</summary>
    /// <param name="layout">Table columns.</param>
    /// <param name="rows">Captured rows.</param>
    /// <param name="predicate">Whether a WHERE clause exists, and its recognized conjuncts.</param>
    /// <param name="choice">Usable indexed paths and the chosen one, which is null for a sequential scan.</param>
    /// <param name="statistics">Published statistics for this table, if any.</param>
    private static void Explain(
        SqlLayout layout,
        Records rows,
        (bool Present, SqlPredicateTerm[]? Terms) predicate,
        (List<SqlAccessPath> Paths, SqlAccessPath? Best) choice,
        SqlTableStatistics? statistics)
    {
        foreach (var path in choice.Paths)
        {
            SqlExplain.Field("scan_considered", $"{path.Scan} {path.Describe(layout)}: {path.Candidates.ToString(CultureInfo.InvariantCulture)}");
        }

        var (estimate, residual) = choice.Best is { } best ? ExplainIndex(layout, best, predicate.Terms!, statistics) : ExplainSequential(rows, predicate.Terms, statistics);
        SqlExplain.Field("statistics_version", statistics?.Version.ToString(CultureInfo.InvariantCulture) ?? "none");
        if (statistics is null)
        {
            return;
        }

        SqlExplain.Field("statistics_fresh", statistics.Describes(rows).ToString());
        if (predicate.Present)
        {
            SqlExplain.Field("filter_estimated_rows", residual is null ? "unknown" : Filtered(estimate, residual, statistics));
        }
    }

    /// <summary>Reports a sequential scan.</summary>
    /// <param name="rows">Captured rows.</param>
    /// <param name="terms">Recognized conjuncts.</param>
    /// <param name="statistics">Published statistics.</param>
    /// <returns>Scan estimate and the conjuncts left to the filter.</returns>
    private static (long Estimate, SqlPredicateTerm[]? Residual) ExplainSequential(Records rows, SqlPredicateTerm[]? terms, SqlTableStatistics? statistics)
    {
        SqlExplain.Scan("sequential", rows.Count);
        return (Estimated(statistics?.Rows, rows.Count), terms);
    }

    /// <summary>Reports an indexed scan and its retained residual.</summary>
    /// <param name="layout">Table columns.</param>
    /// <param name="best">Chosen path.</param>
    /// <param name="terms">Recognized conjuncts.</param>
    /// <param name="statistics">Published statistics.</param>
    /// <returns>Scan estimate and the conjuncts the probe does not guarantee.</returns>
    private static (long Estimate, SqlPredicateTerm[]? Residual) ExplainIndex(SqlLayout layout, SqlAccessPath best, SqlPredicateTerm[] terms, SqlTableStatistics? statistics)
    {
        var index = best.Describe(layout);
        SqlExplain.Scan(best.Scan, best.Candidates);
        SqlExplain.Field("scan_index", index);
        var residual = Array.FindAll(terms, term => Array.IndexOf(best.Consumed, term) < 0);
        SqlExplain.Field("scan_residual", residual.Length == 0 ? "none" : string.Join(" AND ", Array.ConvertAll(residual, static term => term.Text)));
        return (Estimated(statistics?.Estimate(index, best.Probes), best.Candidates), residual);
    }

    /// <summary>Reports a scan estimate and where it came from.</summary>
    /// <param name="estimate">Statistics estimate, if available.</param>
    /// <param name="candidates">Exact candidate count.</param>
    /// <returns>Reported estimate.</returns>
    private static long Estimated(long? estimate, long candidates)
    {
        SqlExplain.Field("scan_estimated_rows", (estimate ?? candidates).ToString(CultureInfo.InvariantCulture));
        SqlExplain.Field("scan_estimate_source", estimate is null ? "exact" : "statistics");
        return estimate ?? candidates;
    }

    /// <summary>Applies residual selectivities to a scan estimate.</summary>
    /// <param name="estimate">Scan estimate.</param>
    /// <param name="residual">Conjuncts left to the filter.</param>
    /// <param name="statistics">Published statistics.</param>
    /// <returns>Rounded invariant estimate.</returns>
    private static string Filtered(long estimate, SqlPredicateTerm[] residual, SqlTableStatistics statistics)
    {
        var expected = (double)estimate;
        foreach (var term in residual)
        {
            expected *= statistics.Selectivity(term);
        }

        return ((long)Math.Round(expected)).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Selects the conjuncts that supply an index key.</summary>
    /// <param name="equalities">First equality per column.</param>
    /// <param name="positions">Key columns.</param>
    /// <param name="functions">Indexed transformations in key order.</param>
    /// <returns>Consumed conjuncts.</returns>
    private static SqlPredicateTerm[] Consumed(Dictionary<(int Offset, string? Function), SqlPredicateTerm> equalities, int[] positions, string?[]? functions = null)
    {
        var result = new SqlPredicateTerm[positions.Length];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = equalities[(positions[index], functions?[index])];
        }

        return result;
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
            return GroupAsync(rows, groups.GetValueOrDefault(probe.Current, ImmutableHashSet<object>.Empty), token);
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

    /// <summary>Constructs an exact key in index order from a subset of the equality conjuncts.</summary>
    /// <param name="terms">First equality per column.</param>
    /// <param name="positions">Ordered column positions.</param>
    /// <param name="functions">Indexed transformations in key order.</param>
    /// <returns>Lookup key or null if any key column is unconstrained.</returns>
    private static object? Key(Dictionary<(int Offset, string? Function), SqlPredicateTerm> terms, int[] positions, string?[]? functions = null)
    {
        if (positions.Length == 0)
        {
            return null;
        }

        var parts = new object?[positions.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            if (!terms.TryGetValue((positions[index], functions?[index]), out var term))
            {
                return null;
            }

            parts[index] = term.Key;
        }

        return parts.Length == 1 ? parts[0] : new SqlCompositeKey(parts);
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
