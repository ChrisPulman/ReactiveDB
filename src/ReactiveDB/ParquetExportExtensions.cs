// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Fluent atomic Parquet file export.</summary>
public static class ParquetExportExtensions
{
    /// <summary>Extension members for asynchronous rows.</summary>
    /// <param name="rows">Input rows.</param>
    extension(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        /// <summary>Exports rows to a file with atomic publication.</summary>
        /// <param name="schema">Ordered column names and CLR types.</param>
        /// <param name="path">Destination file path.</param>
        /// <param name="cancellationToken">Cancellation signal.</param>
        /// <returns>The exported row count.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask<long> ExportParquetAsync(IReadOnlyDictionary<string, Type> schema, string path, CancellationToken cancellationToken) =>
            Parquet.ExportAsync(rows, schema, path, cancellationToken);
    }
}
