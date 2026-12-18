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
        var names = file
            ? new[] { MetadataFileName, "created_by", "num_rows", "num_row_groups", "format_version", "num_columns" }
            : new[]
            {
                MetadataFileName, "row_group_id", "path_in_schema", "compression", "num_values", "data_page_offset", "dictionary_page_offset",
                "total_compressed_size", "total_uncompressed_size",
            };
        var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            columns.Add(name, row => row[name]);
        }

        var rows = MetadataRowsAsync(source, file, cancellationToken);
        await foreach (var row in rows.QuerySql(sql, columns, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Materializes existing typed metadata as stable SQL rows.</summary>
    /// <param name="source">Caller-owned source.</param>
    /// <param name="file">Whether to read file metadata.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Metadata rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> MetadataRowsAsync(Stream source, bool file, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (file)
        {
            var metadata = await ReadFileMetadataAsync(source, cancellationToken).ConfigureAwait(false);
            yield return new Dictionary<string, object?>
            {
                [MetadataFileName] = "input", ["created_by"] = metadata.CreatedBy, ["num_rows"] = metadata.RowCount,
                ["num_row_groups"] = (long)metadata.RowGroupCount, ["format_version"] = (long)metadata.Version, ["num_columns"] = (long)metadata.ColumnCount,
            };
        }
        else
        {
            var metadataRows = await ReadColumnMetadataAsync(source, cancellationToken).ConfigureAwait(false);
            for (var index = 0; index < metadataRows.Count; index++)
            {
                var metadata = metadataRows[index];
                cancellationToken.ThrowIfCancellationRequested();
                yield return new Dictionary<string, object?>
                {
                    [MetadataFileName] = "input", ["row_group_id"] = (long)metadata.RowGroupIndex, ["path_in_schema"] = string.Join(", ", metadata.Path),
                    ["compression"] = metadata.Codec, ["num_values"] = metadata.NumValues, ["data_page_offset"] = metadata.DataPageOffset,
                    ["dictionary_page_offset"] = metadata.DictionaryPageOffset, ["total_compressed_size"] = metadata.CompressedSize, ["total_uncompressed_size"] = metadata.UncompressedSize,
                };
            }
        }
    }
}
