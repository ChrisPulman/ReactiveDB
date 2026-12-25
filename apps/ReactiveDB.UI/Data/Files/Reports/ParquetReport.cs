// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Unicode;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes a Parquet file from its footer.</summary>
internal static class ParquetReport
{
    /// <summary>Title of the list of Bloom filters.</summary>
    internal const string BloomFilters = "Bloom filters";

    /// <summary>Title of the column with the row group.</summary>
    private const string Group = "Row group";

    /// <summary>Title of the column with the column name.</summary>
    private const string Column = "Column";

    /// <summary>Title of the compressed size.</summary>
    private const string Stored = "Bytes in the file";

    /// <summary>Title of the size after decompression.</summary>
    private const string Plain = "Bytes without compression";

    /// <summary>Reads the footer.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Overview, row groups, columns, column chunks, schema, metadata and Bloom filters.</returns>
    internal static async Task<FileReport> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        var file = await Parquet.ReadFileMetadataAsync(stream, cancellationToken).ConfigureAwait(false);
        stream.Position = 0;
        var chunks = await Parquet.ReadColumnMetadataAsync(stream, cancellationToken).ConfigureAwait(false);
        stream.Position = 0;
        var schema = await FileSchemas.ParquetAsync(stream, cancellationToken).ConfigureAwait(false);
        stream.Position = 0;
        var metadata = await Parquet.ReadKeyValueMetadataAsync(stream, cancellationToken).ConfigureAwait(false);
        var (columns, compressed, uncompressed) = Columns(chunks);
        var facts = FileReports.File(path, "Parquet");
        facts.AddRange(
        [
            ("Rows", file.RowCount),
            ("Row groups", (long)file.RowGroupCount),
            ("Columns", (long)file.ColumnCount),
            ("Written by", file.CreatedBy),
            ("Format version", (long)file.Version),
            ("Data in the file", StatusText.Size(compressed)),
            ("Data without compression", StatusText.Size(uncompressed)),
        ]);
        return new(facts, [RowGroups(chunks, file.RowCount), columns, Chunks(chunks), SchemaField.List(schema), Metadata(metadata), Filters(path, chunks)]);
    }

    /// <summary>Lists the row groups.</summary>
    /// <param name="chunks">Column chunks in file order.</param>
    /// <param name="total">Rows of the file.</param>
    /// <returns>The list.</returns>
    private static FileList RowGroups(IReadOnlyList<ParquetColumnMetadata> chunks, long total)
    {
        var groups = new List<(long Rows, long Compressed, long Uncompressed, long Offset)>();
        foreach (var chunk in chunks)
        {
            if (chunk.RowGroupIndex >= groups.Count)
            {
                groups.Add((long.MaxValue, 0, 0, long.MaxValue));
            }

            // Lists have at least one value for each row, and other columns exactly one.
            var (rows, compressed, uncompressed, offset) = groups[^1];
            var start = Math.Min(chunk.DictionaryPageOffset is { } dictionary and > 0 ? dictionary : long.MaxValue, chunk.DataPageOffset);
            groups[^1] = (Math.Min(rows, chunk.NumValues), compressed + chunk.CompressedSize, uncompressed + chunk.UncompressedSize, Math.Min(offset, start));
        }

        var sum = 0L;
        foreach (var group in groups)
        {
            sum += group.Rows;
        }

        var result = new object?[groups.Count][];
        for (var index = 0; index < result.Length; index++)
        {
            var (rows, compressed, uncompressed, offset) = groups[index];
            result[index] = [(long)index, sum == total ? rows : null, compressed, uncompressed, offset];
        }

        return new("Row groups", [Group, "Rows", Stored, Plain, "Position"], result);
    }

    /// <summary>Adds up the chunks of each column.</summary>
    /// <param name="chunks">Column chunks.</param>
    /// <returns>The list, and the size of all columns with and without compression.</returns>
    private static (FileList List, long Compressed, long Uncompressed) Columns(IReadOnlyList<ParquetColumnMetadata> chunks)
    {
        var columns = new OrderedDictionary<string, ParquetColumnSummary>(StringComparer.Ordinal);
        var (compressed, uncompressed) = (0L, 0L);
        foreach (var chunk in chunks)
        {
            var name = string.Join('.', chunk.Path);
            if (!columns.TryGetValue(name, out var column))
            {
                column = new();
                columns.Add(name, column);
            }

            column.Add(chunk);
            compressed += chunk.CompressedSize;
            uncompressed += chunk.UncompressedSize;
        }

        var rows = new object?[columns.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            var (name, column) = columns.GetAt(index);
            rows[index] = column.Row(name, compressed);
        }

        string[] titles = [Column, Stored, "Share in %", Plain, "Missing values", "Smallest", "Largest", "Compression", "Encodings"];
        return (new("Columns", titles, rows), compressed, uncompressed);
    }

    /// <summary>Lists every column chunk.</summary>
    /// <param name="chunks">Column chunks.</param>
    /// <returns>The list.</returns>
    private static FileList Chunks(IReadOnlyList<ParquetColumnMetadata> chunks)
    {
        var rows = new object?[Math.Min(chunks.Count, FileList.MaximumRows)][];
        for (var index = 0; index < rows.Length; index++)
        {
            var chunk = chunks[index];
            rows[index] =
            [
                (long)chunk.RowGroupIndex,
                string.Join('.', chunk.Path),
                chunk.NumValues,
                chunk.Statistics?.NullCount,
                chunk.Statistics?.DistinctCount,
                chunk.MinimumValue ?? chunk.Minimum,
                chunk.MaximumValue ?? chunk.Maximum,
                chunk.CompressedSize,
                chunk.UncompressedSize,
                ParquetNames.Codec(chunk.Codec),
                ParquetNames.Encoding(chunk.Encodings),
                chunk.DataPageOffset,
                chunk.DictionaryPageOffset,
            ];
        }

        string[] titles =
        [
            Group, Column, "Values", "Missing values", "Distinct values", "Smallest", "Largest", Stored, Plain, "Compression", "Encodings",
            "First data page", "Dictionary page",
        ];
        return new("Column chunks", titles, rows) { Note = FileList.Limit(chunks.Count, "column chunk") };
    }

    /// <summary>Lists the metadata that the writer added.</summary>
    /// <param name="metadata">Keys and values.</param>
    /// <returns>The list.</returns>
    private static FileList Metadata(IReadOnlyList<KeyValuePair<string, byte[]?>> metadata)
    {
        var rows = new object?[metadata.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            var value = metadata[index].Value;
            rows[index] = [metadata[index].Key, value is not null && Utf8.IsValid(value) ? Encoding.UTF8.GetString(value) : value];
        }

        return new("Metadata", ["Key", "Value"], rows);
    }

    /// <summary>Lists the Bloom filters when the user wants to see them, because each one is read separately.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="chunks">Column chunks.</param>
    /// <returns>The list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FileList Filters(string path, IReadOnlyList<ParquetColumnMetadata> chunks)
    {
        var columns = BloomProbe.Columns(chunks);
        return FileList.Later(BloomFilters, (progress, token) => FiltersAsync(path, columns, progress, token));
    }

    /// <summary>Reads the Bloom filters.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="columns">Columns that hold values.</param>
    /// <param name="progress">Receives the current column.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The list.</returns>
    private static async Task<FileList> FiltersAsync(string path, List<IReadOnlyList<string>> columns, IProgress<string> progress, CancellationToken cancellationToken)
    {
        var rows = new List<object?[]>();
        await using var stream = TableFiles.OpenShared(path);
        for (var index = 0; index < columns.Count; index++)
        {
            progress.Report($"Reading column {index + 1:N0} of {columns.Count:N0}");
            stream.Position = 0;
            var filters = await Parquet.ReadBloomFiltersAsync(stream, columns[index], cancellationToken).ConfigureAwait(false);
            for (var group = 0; group < filters.Count; group++)
            {
                if (filters[group] is { } filter)
                {
                    rows.Add([string.Join('.', columns[index]), (long)group, (long)filter.ToBytes().Length]);
                }
            }
        }

        return new(BloomFilters, [Column, Group, "Bytes"], [.. rows])
        {
            Note = rows.Count == 0
                ? "The file has no Bloom filters."
                : "A Bloom filter tells which row groups cannot contain a value. Use 'Test a value' to try one.",
        };
    }
}
