// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Materializes SQL against observed immutable catalogs.</summary>
internal static class QueryObservationMaterializer
{
    /// <summary>Materializes one query per observed snapshot.</summary>
    /// <param name="snapshots">Committed snapshots.</param>
    /// <param name="sql">SQL query.</param>
    /// <param name="cancellationToken">Observation cancellation.</param>
    /// <returns>Immutable versioned results.</returns>
    internal static async IAsyncEnumerable<QueryObservation> ObserveSnapshots(
        IAsyncEnumerable<DatabaseSnapshot> snapshots,
        string sql,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var cursor = snapshots.GetAsyncEnumerator(cancellationToken);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var snapshot = cursor.Current;
                var rows = System.Collections.Immutable.ImmutableArray.CreateBuilder<System.Collections.Immutable.ImmutableDictionary<string, object?>>();
                await foreach (var row in snapshot.QuerySql(sql, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    rows.Add(System.Collections.Immutable.ImmutableDictionary.ToImmutableDictionary(row, StringComparer.OrdinalIgnoreCase));
                }

                yield return new QueryObservation(snapshot.Version, rows.ToImmutable());
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }
}
