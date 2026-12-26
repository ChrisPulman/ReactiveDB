// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Queries typed footer metadata.</summary>
public static partial class Parquet
{
    /// <summary>The caller-owned source name column.</summary>
    private const string MetadataFileName = "file_name";

    /// <summary>Gets the shared readers of file metadata by output column.</summary>
    internal static Dictionary<string, Func<ParquetFileMetadata, object?>> FileMetadataReaders { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [MetadataFileName] = static _ => "input",
        ["created_by"] = static row => row.CreatedBy,
        ["num_rows"] = static row => row.RowCount,
        ["num_row_groups"] = static row => (long)row.RowGroupCount,
        ["format_version"] = static row => (long)row.Version,
        ["num_columns"] = static row => (long)row.ColumnCount,
    };

    /// <summary>Gets the shared readers of column chunk metadata by output column.</summary>
    internal static Dictionary<string, Func<ParquetColumnMetadata, object?>> ColumnMetadataReaders { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [MetadataFileName] = static _ => "input",
        ["row_group_id"] = static row => (long)row.RowGroupIndex,
        ["path_in_schema"] = static row => string.Join(", ", row.Path),
        ["column_id"] = static row => (long)row.ColumnId,
        ["encodings"] = static row => string.Join(", ", row.Encodings),
        ["stats_null_count"] = static row => row.Statistics?.NullCount,
        ["stats_distinct_count"] = static row => row.Statistics?.DistinctCount,
        ["stats_min"] = static row => row.Minimum,
        ["stats_max"] = static row => row.Maximum,
        ["stats_min_value"] = static row => row.MinimumValue,
        ["stats_max_value"] = static row => row.MaximumValue,
        ["stats_min_raw"] = static row => row.Statistics?.LegacyMin,
        ["stats_max_raw"] = static row => row.Statistics?.LegacyMax,
        ["stats_min_value_raw"] = static row => row.Statistics?.MinValue,
        ["stats_max_value_raw"] = static row => row.Statistics?.MaxValue,
        ["min_is_exact"] = static row => row.Statistics?.IsMinValueExact,
        ["max_is_exact"] = static row => row.Statistics?.IsMaxValueExact,
        ["compression"] = static row => row.Codec,
        ["num_values"] = static row => row.NumValues,
        ["data_page_offset"] = static row => row.DataPageOffset,
        ["dictionary_page_offset"] = static row => row.DictionaryPageOffset,
        ["total_compressed_size"] = static row => row.CompressedSize,
        ["total_uncompressed_size"] = static row => row.UncompressedSize,
    };

    /// <summary>Executes a bound metadata query without decoding pages.</summary>
    /// <param name="source">Caller-owned source.</param>
    /// <param name="sql">Bound SQL.</param>
    /// <param name="file">Whether to read file metadata.</param>
    /// <param name="limits">Optional read limits.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Selected rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryMetadataAsync(
        Stream source,
        string sql,
        bool file,
        ParquetReadLimits? limits,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        new ParquetReadBudget(limits).CheckFile(source.Length);
        var rows = file
            ? QueryFileMetadata(await ReadFileMetadataAsync(source, cancellationToken).ConfigureAwait(false), sql, cancellationToken)
            : QueryColumnMetadata(await ReadColumnMetadataAsync(source, cancellationToken).ConfigureAwait(false), sql, cancellationToken);
        await foreach (var row in rows.ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Projects a single file record using the ordinary stream binder.</summary>
    /// <param name="metadata">Validated file metadata.</param>
    /// <param name="sql">Bound query.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Selected rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryFileMetadata(ParquetFileMetadata metadata, string sql, CancellationToken token) =>
        new[] { metadata }.ToAsyncEnumerable().QuerySql(sql, FileMetadataReaders, token);

    /// <summary>Reads projected fields directly from the captured column chunks.</summary>
    /// <param name="metadata">Validated column metadata in row group order.</param>
    /// <param name="sql">Bound query.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Selected rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryColumnMetadata(IReadOnlyList<ParquetColumnMetadata> metadata, string sql, CancellationToken token) =>
        metadata.ToAsyncEnumerable().QuerySql(sql, ColumnMetadataReaders, token);
}
