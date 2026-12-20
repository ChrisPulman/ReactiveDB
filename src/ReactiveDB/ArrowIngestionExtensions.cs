// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Atomic ingestion of bounded Arrow IPC data into typed tables.</summary>
public static class ArrowIngestionExtensions
{
    /// <summary>Typed Arrow ingestion members.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Immutable row type.</typeparam>
    /// <param name="table">Destination table.</param>
    extension<TKey, TRow>(Table<TKey, TRow> table)
        where TKey : notnull
    {
        /// <summary>Decodes an Arrow IPC stream and inserts all projected rows in one commit.</summary>
        /// <param name="source">Readable input, which remains open.</param>
        /// <param name="limits">Byte, row and cell limits for the entire input.</param>
        /// <param name="projector">Creates an immutable row from a batch and a zero-based index within that batch.</param>
        /// <param name="cancellationToken">Cancels decoding, projection and insertion before publication.</param>
        /// <returns>The committed table version.</returns>
        /// <exception cref="ArgumentNullException">The table, source, limits or projector is null.</exception>
        /// <exception cref="InvalidDataException">The input exceeds a configured limit.</exception>
        public ValueTask<long> InsertArrowStreamAsync(
            Stream source,
            ArrowReadLimits limits,
            Func<ArrowManagedBatch, int, TRow> projector,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(table);
            ArgumentNullException.ThrowIfNull(projector);
            var batches = ArrowIpc.ReadBatchesAsync(source, limits, cancellationToken);
            return InsertBatchesAsync(table, batches, projector, cancellationToken);
        }

        /// <summary>Decodes an Arrow IPC file and inserts all projected rows in one commit.</summary>
        /// <param name="source">Readable seekable input, which remains open.</param>
        /// <param name="limits">Byte, row and cell limits for the entire input.</param>
        /// <param name="projector">Creates an immutable row from a batch and a zero-based index within that batch.</param>
        /// <param name="cancellationToken">Cancels decoding, projection and insertion before publication.</param>
        /// <returns>The committed table version.</returns>
        /// <exception cref="ArgumentNullException">The table, source, limits or projector is null.</exception>
        /// <exception cref="InvalidDataException">The input exceeds a configured limit.</exception>
        public ValueTask<long> InsertArrowFileAsync(
            Stream source,
            ArrowReadLimits limits,
            Func<ArrowManagedBatch, int, TRow> projector,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(table);
            ArgumentNullException.ThrowIfNull(projector);
            var batches = ArrowIpc.ReadFileBatchesAsync(source, limits, cancellationToken);
            return InsertBatchesAsync(table, batches, projector, cancellationToken);
        }
    }

    /// <summary>Stages entire batches before submitting one atomic insert.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Immutable row type.</typeparam>
    /// <param name="table">Destination table.</param>
    /// <param name="batches">Bounded sequence of decoded batches.</param>
    /// <param name="projector">Batch and row index mapper.</param>
    /// <param name="cancellationToken">Enumeration and publication cancellation.</param>
    /// <returns>Committed table version.</returns>
    private static async ValueTask<long> InsertBatchesAsync<TKey, TRow>(
        Table<TKey, TRow> table,
        IAsyncEnumerable<ArrowManagedBatch> batches,
        Func<ArrowManagedBatch, int, TRow> projector,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        var rows = new List<TRow>();
        var cursor = batches.GetAsyncEnumerator(cancellationToken);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var batch = cursor.Current;
                _ = rows.EnsureCapacity(checked(rows.Count + batch.Length));
                for (var row = 0; row < batch.Length; row++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    rows.Add(projector(batch, row));
                }
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        return await table.InsertAsync(rows, cancellationToken).ConfigureAwait(false);
    }
}
