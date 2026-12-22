// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads Parquet column metadata.</summary>
public static partial class Parquet
{
    /// <summary>ColumnMetaData field containing optional column statistics.</summary>
    private const int ColumnStatisticsField = 12;

    /// <summary>Reads column chunk metadata without decoding data pages, leaving the source open.</summary>
    /// <param name="source">Readable seekable source stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Column metadata in row group and column order.</returns>
    /// <exception cref="ArgumentNullException">Source is null.</exception>
    /// <exception cref="ArgumentException">Source is unreadable or not seekable.</exception>
    /// <exception cref="FormatException">Metadata is invalid.</exception>
    public static async Task<IReadOnlyList<ParquetColumnMetadata>> ReadColumnMetadataAsync(Stream source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(source));
        }

        var (metadata, footerStart) = await ReadFooterAsync(source, cancellationToken).ConfigureAwait(false);
        var result = new List<ParquetColumnMetadata>();
        var groupIndex = 0;
        long totalRows = 0;
        foreach (var groupValue in ReadList(metadata, ReadValue4))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var group = ReadStruct(groupValue);
            var rows = ReadNumber(group, ReadValue3);
            if (rows < 0 || rows > long.MaxValue - totalRows)
            {
                throw new FormatException("Invalid row group count.");
            }

            totalRows += rows;
            var columnIndex = 0;
            foreach (var chunkValue in ReadList(group, 1))
            {
                var column = ReadColumnMetadataChunk(chunkValue, groupIndex, footerStart) with { ColumnId = columnIndex };
                columnIndex++;
                result.Add(DecodeMetadataStatistics(column, metadata));
            }

            groupIndex++;
        }

        if (totalRows != ReadNumber(metadata, ReadValue3))
        {
            throw new FormatException("File row count mismatch.");
        }

        return result.AsReadOnly();
    }

    /// <summary>Parses one column chunk.</summary>
    /// <param name="chunkValue">Column chunk.</param>
    /// <param name="groupIndex">Group index.</param>
    /// <param name="footerStart">Footer boundary.</param>
    /// <returns>Column metadata.</returns>
    /// <exception cref="FormatException">Metadata is invalid.</exception>
    private static ParquetColumnMetadata ReadColumnMetadataChunk(object chunkValue, int groupIndex, long footerStart)
    {
        var chunk = ReadStruct(chunkValue);
        if (chunk.ContainsKey(1))
        {
            throw new FormatException("External column files are unsupported.");
        }

        var detail = ReadStruct(chunk.GetValueOrDefault(ReadValue3));
        var pathValues = ReadList(detail, ReadValue3);
        var path = new string[pathValues.Count];
        for (var index = 0; index < path.Length; index++)
        {
            path[index] = ReadTextValue(pathValues[index]);
            if (string.IsNullOrEmpty(path[index]))
            {
                throw new FormatException("Empty column path component.");
            }
        }

        var encodingValues = ReadList(detail, ReadValue2);
        var encodings = new long[encodingValues.Count];
        for (var index = 0; index < encodings.Length; index++)
        {
            encodings[index] = ReadNumber(new Dictionary<int, object> { [1] = encodingValues[index] }, 1);
        }

        var values = ReadNumber(detail, ReadValue5);
        var uncompressed = ReadNumber(detail, ReadValue6);
        var compressed = ReadNumber(detail, ReadValue7);
        var dataOffset = ReadNumber(detail, ReadDataOffsetField);
        long? dictionaryOffset = detail.ContainsKey(ReadDictionaryOffsetField) ? ReadNumber(detail, ReadDictionaryOffsetField) : null;
        dictionaryOffset = dictionaryOffset == 0 ? null : dictionaryOffset;
        var start = dictionaryOffset ?? dataOffset;
        ValidateColumnMetadata(path.Length, values, uncompressed, compressed, start);
        ValidateColumnMetadataOffsets(compressed, start, dataOffset, dictionaryOffset, footerStart, values);

        return new(groupIndex, Array.AsReadOnly(path), ReadNumber(detail, ReadValue4), compressed, uncompressed, values, dataOffset, dictionaryOffset, Array.AsReadOnly(encodings))
        {
            PhysicalType = detail.ContainsKey(1) ? ReadNumber(detail, 1) : null,
            Statistics = detail.TryGetValue(ColumnStatisticsField, out var statistics) ? ParquetColumnStatistics.Parse(ReadStruct(statistics), values) : null,
        };
    }

    /// <summary>Validates counts and chunk boundaries.</summary>
    /// <param name="pathCount">Path component count.</param>
    /// <param name="values">Value count.</param>
    /// <param name="uncompressed">Uncompressed size.</param>
    /// <param name="compressed">Compressed size.</param>
    /// <param name="start">Chunk start.</param>
    /// <exception cref="FormatException">Metadata is invalid.</exception>
    private static void ValidateColumnMetadata(
        int pathCount,
        long values,
        long uncompressed,
        long compressed,
        long start)
    {
        if (pathCount == 0
            || values < 0
            || uncompressed < 0
            || compressed < 0
            || start < ReadValue4)
        {
            throw new FormatException("Invalid column chunk counts.");
        }
    }

    /// <summary>Validates page offsets.</summary>
    /// <param name="compressed">Compressed size.</param>
    /// <param name="start">Chunk start.</param>
    /// <param name="dataOffset">Data page offset.</param>
    /// <param name="dictionaryOffset">Dictionary offset.</param>
    /// <param name="footerStart">Footer boundary.</param>
    /// <param name="values">Encoded value count.</param>
    /// <exception cref="FormatException">Offsets are invalid.</exception>
    private static void ValidateColumnMetadataOffsets(long compressed, long start, long dataOffset, long? dictionaryOffset, long footerStart, long values)
    {
        if (dataOffset == 0 && values == 0)
        {
            dataOffset = start;
            dictionaryOffset = null;
        }

        if (dataOffset >= footerStart
            || compressed > footerStart - start
            || dataOffset - start >= compressed
            || (dictionaryOffset.HasValue && dictionaryOffset.Value >= dataOffset))
        {
            throw new FormatException("Invalid column chunk metadata.");
        }
    }
}
