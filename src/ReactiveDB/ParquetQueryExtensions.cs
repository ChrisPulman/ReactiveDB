// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Fluent queries over Parquet streams.</summary>
public static class ParquetQueryExtensions
{
    /// <summary>Extension members for streams.</summary>
    /// <param name="source">The caller-owned stream.</param>
    extension(Stream source)
    {
        /// <summary>Executes SQL over the supplied stream.</summary>
        /// <param name="sql">The SELECT query.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The query rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetAsync(string sql, CancellationToken cancellationToken) =>
            Parquet.QueryParquetAsync(source, sql, cancellationToken);

        /// <summary>Executes SQL over the stream using the supplied read limits.</summary>
        /// <param name="sql">The SELECT query.</param>
        /// <param name="limits">File size and cumulative decoding limits per enumeration.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The query rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetAsync(string sql, ParquetReadLimits limits, CancellationToken cancellationToken) =>
            Parquet.QueryParquetAsync(source, sql, limits, cancellationToken);

        /// <summary>Executes SQL using scan controls and optional read limits.</summary>
        /// <param name="sql">The SELECT query.</param>
        /// <param name="limits">Optional file size and cumulative decoding limits.</param>
        /// <param name="options">Row group scan controls and observer.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The query rows.</returns>
        /// <exception cref="ArgumentNullException">A required argument is null.</exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetAsync(
            string sql,
            ParquetReadLimits? limits,
            ParquetScanOptions options,
            CancellationToken cancellationToken) =>
            Parquet.QueryParquetAsync(source, sql, limits, options, cancellationToken);
    }
}
