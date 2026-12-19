// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Exact optimizer statistics collected from one captured table snapshot.</summary>
/// <param name="SnapshotVersion">Table snapshot version observed by collection.</param>
/// <param name="Source">Weak identity of the analyzed row version.</param>
/// <param name="Rows">Exact row count.</param>
/// <param name="Columns">Null and distinct counts in declaration order.</param>
/// <param name="Indexes">Distinct keys and keyed rows by index description.</param>
internal sealed record SqlTableStatistics(
    long SnapshotVersion,
    WeakReference Source,
    long Rows,
    SqlColumnStatistics[] Columns,
    ImmutableDictionary<string, SqlIndexStatistics> Indexes)
{
    /// <summary>Documented fallback share of non-null rows satisfying a range or inequality comparison.</summary>
    private const double ComparisonDivisor = 3;

    /// <summary>Gets the published statistics version.</summary>
    internal long Version { get; init; }

    /// <summary>Checks whether these statistics describe the supplied row version exactly.</summary>
    /// <param name="rows">Current rows.</param>
    /// <returns>Whether no write has occurred since collection.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Describes(Records rows) => ReferenceEquals(Source.Target, rows);

    /// <summary>Estimates rows matched by distinct probes of one index.</summary>
    /// <param name="index">Index description.</param>
    /// <param name="probes">Distinct non-null probe keys.</param>
    /// <returns>Estimated rows, or null when the index was not analyzed.</returns>
    internal long? Estimate(string index, int probes)
    {
        if (!Indexes.TryGetValue(index, out var statistics))
        {
            return null;
        }

        return statistics.Distinct == 0 ? 0 : Math.Min(statistics.Keyed, ((statistics.Keyed * probes) + statistics.Distinct - 1) / statistics.Distinct);
    }

    /// <summary>Estimates the fraction of rows satisfying one recognized conjunct.</summary>
    /// <param name="term">Recognized conjunct.</param>
    /// <returns>Selectivity between zero and one.</returns>
    internal double Selectivity(SqlPredicateTerm term)
    {
        var column = Columns[term.Offset];
        var total = (double)Math.Max(Rows, 1);
        var present = (Rows - column.Nulls) / total;
        var equality = column.Distinct == 0 ? 0 : present / column.Distinct;
        return term.Kind switch
        {
            SqlPredicateKind.Equality => equality,
            SqlPredicateKind.List => Math.Min(present, equality * term.Keys!.Count),
            SqlPredicateKind.IsNull => column.Nulls / total,
            SqlPredicateKind.IsNotNull => present,
            _ => present / ComparisonDivisor,
        };
    }
}
