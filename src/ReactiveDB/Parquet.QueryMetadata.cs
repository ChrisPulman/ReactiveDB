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

    /// <summary>Executes a bound metadata query without decoding pages.</summary>
    /// <param name="source">Caller-owned source.</param>
    /// <param name="sql">Bound SQL.</param>
    /// <param name="file">Whether to read file metadata.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Selected rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryMetadataAsync(Stream source, string sql, bool file, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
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
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryFileMetadata(ParquetFileMetadata metadata, string sql, CancellationToken token)
    {
        var columns = new Dictionary<string, Func<ParquetFileMetadata, object?>>(StringComparer.OrdinalIgnoreCase)
        {
            [MetadataFileName] = static _ => "input",
            ["created_by"] = static row => row.CreatedBy,
            ["num_rows"] = static row => row.RowCount,
            ["num_row_groups"] = static row => (long)row.RowGroupCount,
            ["format_version"] = static row => (long)row.Version,
            ["num_columns"] = static row => (long)row.ColumnCount,
        };
        return new[] { metadata }.ToAsyncEnumerable().QuerySql(sql, columns, token);
    }

    /// <summary>Reads projected fields directly from the captured column chunks.</summary>
    /// <param name="metadata">Validated column metadata in row group order.</param>
    /// <param name="sql">Bound query.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Selected rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryColumnMetadata(IReadOnlyList<ParquetColumnMetadata> metadata, string sql, CancellationToken token)
    {
        var columns = new Dictionary<string, Func<ParquetColumnMetadata, object?>>(StringComparer.OrdinalIgnoreCase)
        {
            [MetadataFileName] = static _ => "input",
            ["row_group_id"] = static row => (long)row.RowGroupIndex,
            ["path_in_schema"] = static row => string.Join(", ", row.Path),
            ["compression"] = static row => row.Codec,
            ["num_values"] = static row => row.NumValues,
            ["data_page_offset"] = static row => row.DataPageOffset,
            ["dictionary_page_offset"] = static row => row.DictionaryPageOffset,
            ["total_compressed_size"] = static row => row.CompressedSize,
            ["total_uncompressed_size"] = static row => row.UncompressedSize,
        };
        return metadata.ToAsyncEnumerable().QuerySql(sql, columns, token);
    }
}
