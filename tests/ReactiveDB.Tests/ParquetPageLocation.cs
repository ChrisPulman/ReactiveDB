// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Position and layout of the first data page of a fixture column.</summary>
/// <param name="Version">Data page version.</param>
/// <param name="Encoding">Value encoding name.</param>
/// <param name="Levels">Offset of the definition levels in the file.</param>
/// <param name="Values">Offset of the encoded values in the file, for an uncompressed page.</param>
internal sealed record ParquetPageLocation(int Version, string Encoding, int Levels, int Values)
{
    /// <summary>Names by encoding identifier.</summary>
    private static readonly string[] Encodings =
    [
        "PLAIN", "GROUP_VAR_INT", "PLAIN_DICTIONARY", "RLE", "BIT_PACKED", "DELTA_BINARY_PACKED",
        "DELTA_LENGTH_BYTE_ARRAY", "DELTA_BYTE_ARRAY", "RLE_DICTIONARY", "BYTE_STREAM_SPLIT",
    ];

    /// <summary>Finds the chunk of a top-level column.</summary>
    /// <param name="stream">Fixture.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Chunk metadata.</returns>
    /// <exception cref="InvalidOperationException">The column is absent.</exception>
    internal static async Task<ParquetColumnMetadata> FindAsync(Stream stream, string column)
    {
        foreach (var chunk in await Parquet.ReadColumnMetadataAsync(stream, CancellationToken.None))
        {
            if (chunk.Path[0] == column)
            {
                return chunk;
            }
        }

        throw new InvalidOperationException("The expected column is absent.");
    }

    /// <summary>Reads a page header.</summary>
    /// <param name="file">Whole file.</param>
    /// <param name="start">Page offset.</param>
    /// <returns>Page location.</returns>
    internal static ParquetPageLocation Read(byte[] file, long start)
    {
        const int firstHeader = 5;
        const int firstEncoding = 2;
        const int secondHeader = 8;
        const int secondEncoding = 4;
        const int levelLength = 5;
        var offset = (int)start;
        var header = ParquetCompact.Read(file, ref offset);
        if ((int)header[1] == 0)
        {
            var page = (Dictionary<int, object>)header[firstHeader];
            var levels = offset + sizeof(int);
            return new(1, Encodings[(int)page[firstEncoding]], levels, levels + BitConverter.ToInt32(file, offset));
        }

        var second = (Dictionary<int, object>)header[secondHeader];
        return new(firstEncoding, Encodings[(int)second[secondEncoding]], offset, offset + (int)second[levelLength]);
    }
}
