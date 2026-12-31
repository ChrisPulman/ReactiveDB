// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Prunes direct spatial join predicates with a statement-local envelope snapshot.</summary>
internal static class SqlSpatialJoin
{
    /// <summary>Predicates whose true results imply intersecting envelopes.</summary>
    private static readonly Regex Predicate = new(
        @"\A\s*ST_(?:INTERSECTS|CONTAINS|WITHIN)\s*\(\s*(?<a>(?:\w+\.)?\w+)\s*,\s*(?<b>(?:\w+\.)?\w+)\s*\)\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Binds direct columns from opposite inputs.</summary>
    /// <param name="left">Probe input.</param>
    /// <param name="right">Build input.</param>
    /// <param name="schema">Resolved column ownership.</param>
    /// <param name="condition">Validated SQL condition.</param>
    /// <param name="test">Full exact predicate.</param>
    /// <param name="kind">Join preservation policy.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Indexed execution, or null for an ineligible condition.</returns>
    internal static IAsyncEnumerable<SqlJoinPair>? TryBind(
        IAsyncEnumerable<object> left,
        IAsyncEnumerable<Row> right,
        SqlJoinSchema schema,
        string condition,
        SqlJoinTest test,
        string kind,
        CancellationToken token)
    {
        var match = Predicate.Match(condition);
        if (!match.Success || test.Left is not null || test.Prepare is not null
            || schema.Keys($"{match.Groups["a"].Value} = {match.Groups["b"].Value}") is not { } keys)
        {
            return null;
        }

        SqlExplain.Field("join", "spatial envelope join");
        return Execute(left, right, (keys.Left, keys.Right), test, kind, token);
    }

    /// <summary>Buffers the build side and exactly rechecks envelope candidates in input order.</summary>
    /// <param name="left">Probe input.</param>
    /// <param name="right">Build input.</param>
    /// <param name="columns">Geometry columns.</param>
    /// <param name="test">Exact predicate.</param>
    /// <param name="kind">Join policy.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Matching and preserved pairs.</returns>
    private static async IAsyncEnumerable<SqlJoinPair> Execute(
        IAsyncEnumerable<object> left,
        IAsyncEnumerable<Row> right,
        (string Left, string Right) columns,
        SqlJoinTest test,
        string kind,
        [EnumeratorCancellation] CancellationToken token)
    {
        var rows = await SqlStatementLimits.Active.CollectAsync(right, token).ConfigureAwait(false);
        var (index, unindexed) = Build(rows, columns.Right, token);
        var seen = kind is "RIGHT" or "FULL" ? new bool[rows.Count] : [];
        var departure = new AsyncWork.Departure(AsyncWork.ScanBatch);
        await foreach (var row in left.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            await departure.Visit(token);
            var candidates = Candidates(SqlJoinLink.Read(row, columns.Left), rows.Count, index, unindexed, token);
            foreach (var pair in Probe(row, rows, candidates, test.Test, kind, seen, token))
            {
                yield return pair;
            }
        }

        for (var position = 0; position < seen.Length; position++)
        {
            token.ThrowIfCancellationRequested();
            if (!seen[position])
            {
                yield return new(null, rows[position]);
            }
        }
    }

    /// <summary>Packs valid geometry bounds while retaining invalid operands for exact diagnostics.</summary>
    /// <param name="rows">Buffered rows.</param>
    /// <param name="column">Geometry column.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Envelope snapshot and rows requiring unconditional rechecks.</returns>
    private static (SpatialEnvelopeIndex<int> Index, List<int> Unindexed) Build(List<Row> rows, string column, CancellationToken token)
    {
        var entries = new List<KeyValuePair<int, SpatialEnvelope>>();
        var unindexed = new List<int>();
        for (var position = 0; position < rows.Count; position++)
        {
            token.ThrowIfCancellationRequested();
            var value = rows[position][column];
            if (value is not null && value is not ManagedGeometry)
            {
                unindexed.Add(position);
            }
            else if (Bounds(value) is { } envelope)
            {
                entries.Add(new(position, envelope));
            }
        }

        return (new(entries, token), unindexed);
    }

    /// <summary>Restores source order after inclusive envelope lookup.</summary>
    /// <param name="value">Probe geometry.</param>
    /// <param name="count">Right cardinality.</param>
    /// <param name="index">Packed envelope snapshot.</param>
    /// <param name="unindexed">Invalid operands requiring exact checks.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Candidate row positions.</returns>
    private static List<int> Candidates(object? value, int count, SpatialEnvelopeIndex<int> index, List<int> unindexed, CancellationToken token)
    {
        if (value is not null && value is not ManagedGeometry)
        {
            return [.. Enumerable.Range(0, count)];
        }

        var candidates = new List<int>();
        if (Bounds(value) is { } envelope)
        {
            candidates.AddRange(index.Search(envelope, token));
        }

        candidates.AddRange(unindexed);
        candidates.Sort();
        return candidates;
    }

    /// <summary>Applies exact predicates and the requested probe preservation policy.</summary>
    /// <param name="row">Probe row.</param>
    /// <param name="rows">Build rows.</param>
    /// <param name="candidates">Ordered candidates.</param>
    /// <param name="test">Exact predicate.</param>
    /// <param name="kind">Join policy.</param>
    /// <param name="seen">Optional right match bitmap.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rows for this probe.</returns>
    private static IEnumerable<SqlJoinPair> Probe(object row, List<Row> rows, List<int> candidates, Func<SqlJoinPair, bool?> test, string kind, bool[] seen, CancellationToken token)
    {
        var matched = false;
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            var pair = new SqlJoinPair(row, rows[candidate]);
            if (test(pair) != true)
            {
                continue;
            }

            matched = true;
            if (seen.Length != 0)
            {
                seen[candidate] = true;
            }

            if (kind == "ANTI")
            {
                break;
            }

            yield return pair;
            if (kind == "SEMI")
            {
                break;
            }
        }

        if (!matched && kind is "LEFT" or "FULL" or "ANTI")
        {
            yield return new(row, null);
        }
    }

    /// <summary>Computes inclusive XY bounds, omitting null and recursively empty geometry.</summary>
    /// <param name="value">Geometry value.</param>
    /// <returns>Its envelope, or null for an empty value.</returns>
    private static SpatialEnvelope? Bounds(object? value)
    {
        if (value is not ManagedGeometry geometry)
        {
            return null;
        }

        var (minX, minY, maxX, maxY) = SqlSpatialBounds.Collect(geometry);
        return double.IsPositiveInfinity(minX) ? null : new SpatialEnvelope(minX, minY, maxX, maxY);
    }
}
