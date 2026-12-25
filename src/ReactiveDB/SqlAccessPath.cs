// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>One exact indexed candidate set for a table snapshot.</summary>
/// <param name="Scan">Access path label.</param>
/// <param name="Index">Index name, or the constraint kind for unnamed keys.</param>
/// <param name="Positions">Key columns.</param>
/// <param name="Candidates">Exact candidate rows in the captured snapshot.</param>
/// <param name="Probes">Distinct probe keys.</param>
/// <param name="Consumed">Conjuncts that determine the probe keys.</param>
/// <param name="Read">Reads the candidates.</param>
/// <param name="Projection">Projection defining a secondary equality probe.</param>
internal sealed record SqlAccessPath(
    string Scan,
    string Index,
    int[] Positions,
    int Candidates,
    int Probes,
    SqlPredicateTerm[] Consumed,
    Func<Records, CancellationToken, IAsyncEnumerable<SqlRecord>> Read,
    SqlUniqueIndex? Projection = null)
{
    /// <summary>Names an index and its key columns.</summary>
    /// <param name="layout">Table columns.</param>
    /// <param name="index">Index name or constraint kind.</param>
    /// <param name="positions">Key columns.</param>
    /// <param name="projection">Optional secondary key definition.</param>
    /// <returns>Stable description.</returns>
    internal static string Describe(SqlLayout layout, string index, int[] positions, SqlUniqueIndex? projection = null) =>
        $"{index} ({string.Join(", ", projection?.Fields(layout.Columns) ?? Array.ConvertAll(positions, position => layout.Columns[position].Name))})";

    /// <summary>Names the index and its key columns.</summary>
    /// <param name="layout">Table columns.</param>
    /// <returns>Stable description used by EXPLAIN and statistics.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Describe(SqlLayout layout) => Describe(layout, Index, Positions, Projection);
}
