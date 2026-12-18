// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Fluent queries over file key/value metadata.</summary>
public static class ParquetKeyValueMetadataQueryExtensions
{
    /// <summary>Extension members for streams.</summary>
    /// <param name="source">Caller-owned stream.</param>
    extension(Stream source)
    {
        /// <summary>Queries ordered binary file metadata.</summary>
        /// <param name="sql">SELECT statement.</param>
        /// <param name="cancellationToken">Query cancellation.</param>
        /// <returns>Selected rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryKeyValueMetadataAsync(string sql, CancellationToken cancellationToken) =>
            Parquet.QueryKeyValueMetadataAsync(source, sql, cancellationToken);
    }
}
