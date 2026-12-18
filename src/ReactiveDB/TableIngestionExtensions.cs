// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Incremental ingestion of asynchronous typed rows.</summary>
public static class TableIngestionExtensions
{
    /// <summary>Typed table ingestion members.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Row type.</typeparam>
    /// <param name="table">Destination table.</param>
    extension<TKey, TRow>(Table<TKey, TRow> table)
        where TKey : notnull
    {
        /// <summary>Commits bounded atomic chunks and yields progress after each commit.</summary>
        /// <param name="source">Rows to consume.</param>
        /// <param name="chunkRows">Maximum rows per chunk.</param>
        /// <param name="isolate">Copies each row into an immutable independent value before advancing the source.</param>
        /// <param name="cancellationToken">Cancels consumption and commits.</param>
        /// <returns>Progress for committed chunks only.</returns>
        public IAsyncEnumerable<IngestionProgress> IngestAsync(IAsyncEnumerable<TRow> source, int chunkRows, Func<TRow, TRow> isolate, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(table);
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(isolate);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkRows);
            return IngestCore(table, source, chunkRows, isolate, cancellationToken);
        }
    }

    /// <summary>Consumes rows without prefetching beyond a committed chunk.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Row type.</typeparam>
    /// <param name="table">Destination table.</param>
    /// <param name="source">Source rows.</param>
    /// <param name="chunkRows">Chunk capacity.</param>
    /// <param name="isolate">Immutable row copier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Committed progress.</returns>
    private static async IAsyncEnumerable<IngestionProgress> IngestCore<TKey, TRow>(
        Table<TKey, TRow> table,
        IAsyncEnumerable<TRow> source,
        int chunkRows,
        Func<TRow, TRow> isolate,
        [EnumeratorCancellation] CancellationToken cancellationToken)
        where TKey : notnull
    {
        var rows = new List<TRow>();
        long chunk = 0;
        long total = 0;
        var enumerator = source.GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var available = await enumerator.MoveNextAsync().ConfigureAwait(false);
                if (available)
                {
                    var row = isolate(enumerator.Current);
                    ArgumentNullException.ThrowIfNull(row);
                    rows.Add(row);
                }

                if (rows.Count == chunkRows || (!available && rows.Count > 0))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await table.InsertAsync(rows, cancellationToken).ConfigureAwait(false);
                    total += rows.Count;
                    chunk++;
                    yield return new(chunk, rows.Count, total);
                    rows.Clear();
                }

                if (!available)
                {
                    yield break;
                }
            }
        }
        finally
        {
            await enumerator.DisposeAsync().ConfigureAwait(false);
        }
    }
}
