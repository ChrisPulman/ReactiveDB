// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Data page version 2 serialization.</summary>
public static partial class Parquet
{
    /// <summary>Removes the version 1 length prefixes and counts version 2 rows and nulls.</summary>
    /// <param name="leaf">Buffered physical column.</param>
    /// <param name="page">Selected entries.</param>
    /// <param name="body">Version 1 encoded body.</param>
    /// <returns>Version 2 body and its level and row counts.</returns>
    private static (byte[] Body, int Repetition, int Definition, int Rows, int Nulls) WriteVersion2Body(WriteLeaf leaf, WritePage page, byte[] body)
    {
        var offset = 0;
        var repetitions = leaf.MaxRepetition == 0 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(body);
        offset += leaf.MaxRepetition == 0 ? 0 : sizeof(int) + repetitions;
        var definitions = leaf.MaxDefinition == 0 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(offset));
        var values = offset + (leaf.MaxDefinition == 0 ? 0 : sizeof(int) + definitions);
        var output = new byte[repetitions + definitions + body.Length - values];
        if (leaf.MaxRepetition != 0)
        {
            body.AsSpan(sizeof(int), repetitions).CopyTo(output);
        }

        if (leaf.MaxDefinition != 0)
        {
            body.AsSpan(offset + sizeof(int), definitions).CopyTo(output.AsSpan(repetitions));
        }

        body.AsSpan(values).CopyTo(output.AsSpan(repetitions + definitions));
        var rows = 0;
        for (var index = page.Entry; index < page.End; index++)
        {
            rows += leaf.Repetitions[index] == 0 ? 1 : 0;
        }

        return (output, repetitions, definitions, rows, page.End - page.Entry - page.ValueEnd + page.Value);
    }

    /// <summary>State for version 2 output.</summary>
    private sealed partial class WriteOutput
    {
        /// <summary>Compresses only the value section, leaving both level sections uncompressed.</summary>
        /// <param name="body">Uncompressed page.</param>
        /// <param name="levels">Combined level section length.</param>
        /// <returns>Stored page body.</returns>
        private byte[] CompressVersion2(byte[] body, int levels)
        {
            var values = Compress(body.AsSpan(levels).ToArray());
            var encoded = new byte[levels + values.Length];
            body.AsSpan(0, levels).CopyTo(encoded);
            values.CopyTo(encoded, levels);
            return encoded;
        }

        /// <summary>Serializes a data page version 2 header.</summary>
        /// <param name="rawLength">Uncompressed body length.</param>
        /// <param name="encoded">Stored body.</param>
        /// <param name="count">Number of level entries.</param>
        /// <param name="dictionary">Whether values use dictionary indices.</param>
        /// <param name="levels">Level section lengths and counts.</param>
        /// <param name="location">Column and page ordinals.</param>
        /// <returns>Stored header.</returns>
        private byte[] DataPageHeaderVersion2(
            int rawLength,
            byte[] encoded,
            int count,
            bool dictionary,
            (byte[] Body, int Repetition, int Definition, int Rows, int Nulls) levels,
            (int Column, int Page) location)
        {
            var page = new WriteCompact();
            page.Int(1, WriteValue3);
            page.Int(WriteValue2, rawLength);
            page.Int(WriteValue3, encoded.Length);
            if (options.Checksums)
            {
                page.Int(WriteValue4, unchecked((int)ParquetGzip.Checksum(encoded)));
            }

            var data = new WriteCompact();
            data.Int(1, count);
            data.Int(WriteValue2, levels.Nulls);
            data.Int(WriteValue3, levels.Rows);
            data.Int(WriteValue4, dictionary ? WriteValue8 : 0);
            data.Int(WriteValue5, levels.Definition);
            data.Int(WriteValue6, levels.Repetition);
            data.Bool(WriteValue7, options.Compression != ParquetCompression.Uncompressed);
            page.Struct(WriteValue8, data.Finish());
            return Protect(page.Finish(), ParquetModule.DataPageHeader, location.Column, location.Page);
        }
    }
}
