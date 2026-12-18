// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Queries schema metadata on streams.</summary>
public static class ParquetSchemaQueryExtensions
{
    /// <summary>Stream extension members.</summary>
    /// <param name="source">The caller-owned stream.</param>
    extension(Stream source)
    {
        /// <summary>Executes a schema metadata SELECT.</summary>
        /// <param name="sql">The query.</param>
        /// <param name="cancellationToken">Cancellation.</param>
        /// <returns>The selected metadata rows.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySchemaAsync(string sql, CancellationToken cancellationToken) =>
            Parquet.QuerySchemaAsync(source, sql, cancellationToken);
    }
}
