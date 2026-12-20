// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Atomic ingestion of bounded Parquet data into typed tables.</summary>
public static class ParquetIngestionExtensions
{
    /// <summary>Typed Parquet ingestion members.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Immutable row type.</typeparam>
    /// <param name="table">Destination table.</param>
    extension<TKey, TRow>(Table<TKey, TRow> table)
        where TKey : notnull
    {
        /// <summary>Reads the entire Parquet file and inserts all projected rows in one commit.</summary>
        /// <param name="source">Readable seekable stream, which remains open.</param>
        /// <param name="limits">File size, row, value and decoded byte limits.</param>
        /// <param name="projector">Creates an immutable row from the decoded fields.</param>
        /// <param name="cancellationToken">Cancels reading, projection and insertion before publication.</param>
        /// <returns>The committed table version.</returns>
        /// <exception cref="ArgumentNullException">The table, source, limits or projector is null.</exception>
        /// <exception cref="InvalidDataException">The input exceeds a configured limit.</exception>
        public ValueTask<long> InsertParquetAsync(
            Stream source,
            ParquetReadLimits limits,
            Func<IReadOnlyDictionary<string, object?>, TRow> projector,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(table);
            ArgumentNullException.ThrowIfNull(projector);
            var records = Parquet.ReadAsync(source, limits, cancellationToken);
            return InsertRecordsAsync(table, records, projector, cancellationToken);
        }

        /// <summary>Reads selected Parquet fields by identifier and inserts all projected rows in one commit.</summary>
        /// <param name="source">Readable seekable stream, which remains open.</param>
        /// <param name="projection">Output aliases mapped to required field identifiers.</param>
        /// <param name="limits">File size, row, value and decoded byte limits.</param>
        /// <param name="projector">Creates an immutable row from the fields keyed by output alias.</param>
        /// <param name="cancellationToken">Cancels reading, projection and insertion before publication.</param>
        /// <returns>The committed table version.</returns>
        /// <exception cref="ArgumentNullException">The table, source, projection, limits or projector is null.</exception>
        /// <exception cref="KeyNotFoundException">A requested identifier is absent.</exception>
        /// <exception cref="InvalidDataException">The input exceeds a configured limit.</exception>
        public ValueTask<long> InsertParquetByFieldIdAsync(
            Stream source,
            IReadOnlyDictionary<string, int> projection,
            ParquetReadLimits limits,
            Func<IReadOnlyDictionary<string, object?>, TRow> projector,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(table);
            ArgumentNullException.ThrowIfNull(projector);
            var records = Parquet.ReadByFieldIdAsync(source, projection, limits, cancellationToken);
            return InsertRecordsAsync(table, records, projector, cancellationToken);
        }
    }

    /// <summary>Stages typed rows and releases the decoder before submitting one atomic insert.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Immutable row type.</typeparam>
    /// <param name="table">Destination table.</param>
    /// <param name="records">Bounded sequence of decoded Parquet records.</param>
    /// <param name="projector">Converts a record into a table row.</param>
    /// <param name="cancellationToken">Enumeration and publication cancellation.</param>
    /// <returns>Committed table version.</returns>
    private static async ValueTask<long> InsertRecordsAsync<TKey, TRow>(
        Table<TKey, TRow> table,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records,
        Func<IReadOnlyDictionary<string, object?>, TRow> projector,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        var rows = new List<TRow>();
        var cursor = records.GetAsyncEnumerator(cancellationToken);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                rows.Add(projector(cursor.Current));
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        return await table.InsertAsync(rows, cancellationToken).ConfigureAwait(false);
    }
}
