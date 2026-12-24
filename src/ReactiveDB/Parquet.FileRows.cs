// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads local Parquet file rows with optional row-group pruning.</summary>
public static partial class Parquet
{
    /// <summary>Streams complete physical rows after conservative group pruning.</summary>
    /// <param name="source">Readable seekable file stream, left open.</param>
    /// <param name="sql">Normalized pruning query, or empty to retain all groups.</param>
    /// <param name="options">Optional pruning controls and row-group observer.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Full rows for later SQL evaluation.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The source is not readable and seekable.</exception>
    internal static async ValueTask<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> ReadFileRowsAsync(
        Stream source,
        string sql,
        ParquetScanOptions? options,
        CancellationToken token)
    {
        ValidateReadSource(source);
        var context = await PrepareReadAsync(source, null, token).ConfigureAwait(false);
        var exclude = GroupFilter(source, context, sql, options, token);
        return ReadRowsAsync(source, token, exclude, prepared: context);
    }
}
