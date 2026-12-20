// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Loads bounded physical nested column chunks.</summary>
public static partial class Parquet
{
    /// <summary>Reads raw bytes and conversion metadata without decoding pages.</summary>
    /// <param name="source">Caller-owned readable seekable stream.</param>
    /// <param name="fieldValue">Physical schema element.</param>
    /// <param name="chunkValue">Column chunk metadata.</param>
    /// <param name="leaf">Planned physical path.</param>
    /// <param name="rows">Logical row count.</param>
    /// <param name="footerStart">Exclusive end of data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Raw bytes, physical type, width, codec, value count and conversion schema.</returns>
    /// <exception cref="ArgumentException">The stream cannot be used.</exception>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="FormatException">Metadata is invalid.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<(byte[] Data, string Type, int Width, int Codec, int ValueCount, Dictionary<int, object> Field, long Physical)> ReadNestedChunkAsync(
        Stream source,
        object fieldValue,
        object chunkValue,
        ParquetNestedLeaf leaf,
        long rows,
        long footerStart,
        CancellationToken cancellationToken) =>
        ReadNestedChunkCoreAsync(source, fieldValue, chunkValue, leaf, (rows, footerStart), new(null), cancellationToken);

    /// <summary>Reads raw bytes and conversion metadata without decoding pages.</summary>
    /// <param name="source">Caller-owned readable seekable stream.</param>
    /// <param name="fieldValue">Physical schema element.</param>
    /// <param name="chunkValue">Column chunk metadata.</param>
    /// <param name="leaf">Planned physical path.</param>
    /// <param name="bounds">Logical row count and exclusive end of data.</param>
    /// <param name="budget">Cumulative decode allowance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Raw bytes, physical type, width, codec, value count and conversion schema.</returns>
    /// <exception cref="ArgumentException">The stream cannot be used.</exception>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="FormatException">Metadata is invalid.</exception>
    private static async Task<(byte[] Data, string Type, int Width, int Codec, int ValueCount, Dictionary<int, object> Field, long Physical)> ReadNestedChunkCoreAsync(
        Stream source,
        object fieldValue,
        object chunkValue,
        ParquetNestedLeaf leaf,
        (long Rows, long FooterStart) bounds,
        ParquetReadBudget budget,
        CancellationToken cancellationToken)
    {
        var (rows, footerStart) = bounds;
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(leaf);
        cancellationToken.ThrowIfCancellationRequested();
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(source));
        }

        if (rows is < 0 or > ReadMaximumGroupRows || footerStart > source.Length)
        {
            throw new FormatException("Invalid row group dimensions.");
        }

        var field = ReadStruct(fieldValue);
        var physical = ReadNumber(field, 1);
        var repetition = ReadNumber(field, ReadValue3);
        if (repetition is < 0 or > ReadValue2 || field.ContainsKey(ReadValue5))
        {
            throw new FormatException("Expected physical leaf schema.");
        }

        var chunk = ReadStruct(chunkValue);
        if (chunk.ContainsKey(1))
        {
            throw new FormatException("External column files are unsupported.");
        }

        var detail = ReadStruct(chunk.GetValueOrDefault(ReadValue3));
        var (type, width, codec, count) = ReadNestedDetail(field, detail, leaf, physical, rows, cancellationToken);

        ReadUuidOrConvert(field, physical, width, []);
        var (start, size) = ReadChunkBounds(detail, footerStart);
        budget.ConsumeValues(count);
        var data = new byte[(int)size];
        source.Position = start;
        await source.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);
        return (data, type, width, codec, (int)count, field, physical);
    }

    /// <summary>Validates physical metadata before allocating.</summary>
    /// <param name="field">Schema.</param>
    /// <param name="detail">Chunk details.</param>
    /// <param name="leaf">Leaf path.</param>
    /// <param name="physical">Physical identifier.</param>
    /// <param name="rows">Logical rows.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Decoder dimensions.</returns>
    /// <exception cref="FormatException">Metadata is invalid.</exception>
    private static (string Type, int Width, int Codec, long Count) ReadNestedDetail(
        Dictionary<int, object> field,
        Dictionary<int, object> detail,
        ParquetNestedLeaf leaf,
        long physical,
        long rows,
        CancellationToken cancellationToken)
    {
        var path = ReadList(detail, ReadValue3);
        var count = ReadNumber(detail, ReadValue5);
        if (ReadNumber(detail, 1) != physical || path.Count != leaf.Path.Count || count is < 0 or > ReadMaximumGroupRows || (leaf.MaxRepetitionLevel == 0 && count != rows))
        {
            throw new FormatException("Column metadata does not match schema.");
        }

        for (var index = 0; index < path.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadTextValue(path[index]) != leaf.Path[index])
            {
                throw new FormatException("Column physical path mismatch.");
            }
        }

        var (type, width, codec) = ReadNestedPhysical(field, detail, physical);
        return (type, width, codec, count);
    }

    /// <summary>Validates decoder physical dimensions.</summary>
    /// <param name="field">Schema.</param>
    /// <param name="detail">Metadata.</param>
    /// <param name="physical">Physical type.</param>
    /// <returns>Type, width and codec.</returns>
    /// <exception cref="FormatException">Dimensions are invalid.</exception>
    private static (string Type, int Width, int Codec) ReadNestedPhysical(Dictionary<int, object> field, Dictionary<int, object> detail, long physical)
    {
        var type = ReadPhysicalType(physical);
        var width = field.ContainsKey(ReadValue2) ? checked((int)ReadNumber(field, ReadValue2)) : 0;
        var codec = checked((int)ReadNumber(detail, ReadValue4));
        if (width < 0 || (physical == ReadValue7 && width == 0) || !ReadNestedCodec(codec))
        {
            throw new FormatException("Invalid physical width or codec.");
        }

        return (type, width, codec);
    }

    /// <summary>Checks supported compression identifiers.</summary>
    /// <param name="codec">Compression identifier.</param>
    /// <returns>Whether compression is supported.</returns>
    private static bool ReadNestedCodec(int codec) => codec is 0 or 1 or ReadValue2 or ReadValue4 or ReadValue6 or ReadValue7;
}
