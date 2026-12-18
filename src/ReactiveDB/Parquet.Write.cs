// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Portable flat Parquet serialization.</summary>
public static partial class Parquet
{
    /// <summary>Wire format constant 2.</summary>
    private const int WriteValue2 = 2;

    /// <summary>Wire format constant 3.</summary>
    private const int WriteValue3 = 3;

    /// <summary>Wire format constant 4.</summary>
    private const int WriteValue4 = 4;

    /// <summary>Wire format constant 5.</summary>
    private const int WriteValue5 = 5;

    /// <summary>Wire format constant 6.</summary>
    private const int WriteValue6 = 6;

    /// <summary>Wire format constant 7.</summary>
    private const int WriteValue7 = 7;

    /// <summary>Wire format constant 8.</summary>
    private const int WriteValue8 = 8;

    /// <summary>Wire format constant 9.</summary>
    private const int WriteValue9 = 9;

    /// <summary>Wire format constant 12.</summary>
    private const int WriteValue12 = 12;

    /// <summary>Wire format constant 15.</summary>
    private const int WriteValue15 = 15;

    /// <summary>Wire format constant 63.</summary>
    private const int WriteValue63 = 63;

    /// <summary>Wire format constant 127.</summary>
    private const int WriteValue127 = 127;

    /// <summary>Wire format constant 128.</summary>
    private const int WriteValue128 = 128;

    /// <summary>Wire format constant 240.</summary>
    private const int WriteValue240 = 240;

    /// <summary>Wire format constant 1024.</summary>
    private const int WriteValue1024 = 1024;

    /// <summary>Writes optional flat columns in bounded groups and returns the row count.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Ordered column names and exact CLR types.</param>
    /// <param name="destination">Writable output stream.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">Invalid schema, stream or values.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        CancellationToken cancellationToken) => WriteAsync(rows, schema, destination, ParquetCompression.Uncompressed, cancellationToken);

    /// <summary>Writes optional flat columns using a selected page codec.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Column schema.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="compression">Page codec.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentException">Invalid stream, schema or values.</exception>
    /// <exception cref="ArgumentNullException">Null arguments.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Unknown codec.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        ParquetCompression compression,
        CancellationToken cancellationToken) => WriteAsync(rows, schema, destination, compression, false, cancellationToken);

    /// <summary>Writes flat columns with optional checksums over stored page bodies.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Column schema.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="compression">Page codec.</param>
    /// <param name="writePageChecksums">Whether to emit page CRC32 checksums.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentException">Invalid stream, schema or values.</exception>
    /// <exception cref="ArgumentNullException">Null arguments.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Unknown codec.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        ParquetCompression compression,
        bool writePageChecksums,
        CancellationToken cancellationToken) => WriteAsync(rows, schema, destination, compression, writePageChecksums, false, cancellationToken);

    /// <summary>Writes flat columns with optional checksums over stored page bodies.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Column schema.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="compression">Page codec.</param>
    /// <param name="writePageChecksums">Whether to emit page CRC32 checksums.</param>
    /// <param name="dictionaryEncoding">Whether repeated string columns use dictionary encoding.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentException">Invalid stream, schema or values.</exception>
    /// <exception cref="ArgumentNullException">Null arguments.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Unknown codec.</exception>
    public static async ValueTask<long> WriteAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        ParquetCompression compression,
        bool writePageChecksums,
        bool dictionaryEncoding,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(destination);

        if (!destination.CanWrite)
        {
            throw new ArgumentException("Stream must be writable.", nameof(destination));
        }

        if (!Enum.IsDefined(compression))
        {
            throw new ArgumentOutOfRangeException(nameof(compression));
        }

        var columnList = new List<KeyValuePair<string, Type>>();
        foreach (var column in schema)
        {
            columnList.Add(column);
        }

        var columns = columnList.ToArray();
        if (columns.Length == 0)
        {
            throw new ArgumentException("Schema must contain columns.", nameof(schema));
        }

        foreach (var c in columns)
        {
            ArgumentException.ThrowIfNullOrEmpty(c.Key);
            _ = WriteType(c.Value);
        }

        using var compressor = compression == ParquetCompression.Zstandard ? new ParquetZstandard.Encoder() : null;
        var writer = new WriteOutput(columns, destination, compression, writePageChecksums, dictionaryEncoding, compressor, cancellationToken);
        return await writer.Run(rows).ConfigureAwait(false);
    }

    /// <summary>Encodes optional levels and plain values.</summary>
    /// <param name="batch">Buffered rows.</param>
    /// <param name="index">Column index.</param>
    /// <param name="type">Physical type name.</param>
    /// <returns>Data page bytes.</returns>
    private static byte[] WriteBody(List<object?[]> batch, int index, string type)
    {
        var levels = new uint[batch.Count];
        var nonNull = new List<object>();
        for (var rowIndex = 0; rowIndex < batch.Count; rowIndex++)
        {
            var value = batch[rowIndex][index];
            if (value is null)
            {
                continue;
            }

            levels[rowIndex] = 1;
            nonNull.Add(value is string text ? Encoding.UTF8.GetBytes(text) : value);
        }

        var values = nonNull.ToArray();
        using var bodyStream = new MemoryStream();
        bodyStream.Write(ParquetRle.Encode(levels, 1, true));
        bodyStream.Write(ParquetPlain.Encode(type, values, type == "FIXED_LEN_BYTE_ARRAY" ? Logical16 : 0));
        return bodyStream.ToArray();
    }

    /// <summary>Builds dictionary pages only for repeated nonnull string values.</summary>
    /// <param name="batch">Buffered rows.</param>
    /// <param name="index">Column index.</param>
    /// <returns>Dictionary values and data body, or null for plain encoding.</returns>
    private static (object[] Values, byte[] Body)? WriteDictionary(List<object?[]> batch, int index)
    {
        var lookup = new Dictionary<string, uint>(StringComparer.Ordinal);
        var values = new List<object>();
        var indices = new List<uint>();
        var levels = new uint[batch.Count];
        for (var row = 0; row < batch.Count; row++)
        {
            if (batch[row][index] is not string text)
            {
                continue;
            }

            levels[row] = 1;
            if (!lookup.TryGetValue(text, out var id))
            {
                id = (uint)values.Count;
                lookup.Add(text, id);
                values.Add(Encoding.UTF8.GetBytes(text));
            }

            indices.Add(id);
        }

        if (values.Count == indices.Count)
        {
            return null;
        }

        var width = 0;
        for (var maximum = values.Count - 1; maximum > 0; maximum >>= 1)
        {
            width++;
        }

        using var stream = new MemoryStream();
        stream.Write(ParquetRle.Encode(levels, 1, true));
        stream.WriteByte((byte)width);
        stream.Write(ParquetRle.Encode(indices.ToArray(), width));
        return (values.ToArray(), stream.ToArray());
    }

    /// <summary>Validates and snapshots one input row.</summary>
    /// <param name="row">Input row.</param>
    /// <param name="columns">Validated schema.</param>
    /// <returns>Snapshot values.</returns>
    /// <exception cref="ArgumentException">Value type mismatch.</exception>
    private static object?[] WriteRow(IReadOnlyDictionary<string, object?> row, KeyValuePair<string, Type>[] columns)
    {
        var values = new object?[columns.Length];
        for (var i = 0; i < columns.Length; i++)
        {
            _ = row.TryGetValue(columns[i].Key, out var value);
            if (value is not null && value.GetType() != columns[i].Value)
            {
                throw new ArgumentException("Value does not match schema.", nameof(row));
            }

            values[i] = WritePhysicalValue(value);
        }

        return values;
    }

    /// <summary>Maps supported schema types.</summary>
    /// <param name="type">CLR type.</param>
    /// <returns>Physical type.</returns>
    /// <exception cref="ArgumentException">Unsupported type.</exception>
    /// <exception cref="ArgumentNullException">Null type.</exception>
    private static (int Id, string Name) WriteType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type == typeof(Guid))
        {
            return (WriteValue7, "FIXED_LEN_BYTE_ARRAY");
        }

        if (type == typeof(bool))
        {
            return (0, "BOOLEAN");
        }

        if (Array.IndexOf(WriteInt32Types, type) >= 0)
        {
            return (1, "INT32");
        }

        if (type == typeof(long) || type == typeof(ulong))
        {
            return (WriteValue2, "INT64");
        }

        if (type == typeof(float))
        {
            return (WriteValue4, "FLOAT");
        }

        if (type == typeof(double))
        {
            return (WriteValue5, "DOUBLE");
        }

        if (type == typeof(string) || type == typeof(byte[]))
        {
            return (WriteValue6, "BYTE_ARRAY");
        }

        throw new ArgumentException("Unsupported schema type.", nameof(type));
    }

    /// <summary>Serializes a signed compact integer.</summary>
    /// <param name="value">Value to encode.</param>
    /// <returns>Compact bytes.</returns>
    private static byte[] WriteNumber(long value)
    {
        var result = new List<byte>();
        var bits = unchecked((ulong)((value << 1) ^ (value >> WriteValue63)));
        while (bits >= WriteValue128)
        {
            result.Add((byte)((bits & WriteValue127) | WriteValue128));
            bits >>= WriteValue7;
        }

        result.Add((byte)bits);
        return result.ToArray();
    }

    /// <summary>Serializes a compact binary string.</summary>
    /// <param name="value">Value to encode.</param>
    /// <returns>Compact bytes.</returns>
    private static byte[] WriteString(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var length = new List<byte>();
        var n = (uint)bytes.Length;
        while (n >= WriteValue128)
        {
            length.Add((byte)((n & WriteValue127) | WriteValue128));
            n >>= WriteValue7;
        }

        length.Add((byte)n);
        length.AddRange(bytes);
        return length.ToArray();
    }

    /// <summary>Owns state for one output file.</summary>
    /// <param name="columns">Validated schema.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="compression">Page codec.</param>
    /// <param name="writePageChecksums">Whether to emit stored page checksums.</param>
    /// <param name="dictionaryEncoding">Whether to dictionary encode repeated strings.</param>
    /// <param name="compressor">Optional export-owned Zstandard compressor.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    private sealed class WriteOutput(
        KeyValuePair<string, Type>[] columns,
        Stream destination,
        ParquetCompression compression,
        bool writePageChecksums,
        bool dictionaryEncoding,
        ParquetZstandard.Encoder? compressor,
        CancellationToken cancellationToken)
    {
        /// <summary>Accumulated row group metadata.</summary>
        private readonly List<byte[]> _groups = [];

        /// <summary>Current row group.</summary>
        private readonly List<object?[]> _batch = [];

        /// <summary>Current file _position.</summary>
        private long _position;

        /// <summary>Consumes and writes the row source.</summary>
        /// <param name="rows">Input rows.</param>
        /// <returns>Written row count.</returns>
        internal async ValueTask<long> Run(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
        {
            long count = 0;
            await Emit("PAR1"u8.ToArray());
            await using var enumerator = rows.GetAsyncEnumerator(cancellationToken);
            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            {
                var row = enumerator.Current;
                cancellationToken.ThrowIfCancellationRequested();
                ArgumentNullException.ThrowIfNull(row);
                var values = WriteRow(row, columns);
                _batch.Add(values);
                count++;
                if (_batch.Count == WriteValue1024)
                {
                    await Flush();
                }
            }

            if (_batch.Count != 0)
            {
                await Flush();
            }

            await Footer(count);
            return count;
        }

        /// <summary>Emits bytes and advances the file _position.</summary>
        /// <param name="bytes">Bytes to emit.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask Emit(byte[] bytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await destination.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            _position += bytes.Length;
        }

        /// <summary>Compresses one dictionary body with the selected page codec.</summary>
        /// <param name="body">Plain page body.</param>
        /// <returns>Stored bytes.</returns>
        private byte[] Compress(byte[] body) => compression switch
        {
            ParquetCompression.Zstandard => compressor!.Compress(body),
            ParquetCompression.Brotli => ParquetBrotli.Compress(body),
            ParquetCompression.Lz4Raw => ParquetLz4.Compress(body),
            ParquetCompression.Gzip => ParquetGzip.Compress(body),
            ParquetCompression.Snappy => ParquetSnappyEncoder.Compress(body),
            _ => body,
        };

        /// <summary>Writes an optional dictionary page.</summary>
        /// <param name="dictionary">Dictionary values and data.</param>
        /// <param name="type">Physical type.</param>
        /// <returns>Stored and raw sizes.</returns>
        private async ValueTask<(int Stored, int Raw)> EmitDictionary((object[] Values, byte[] Body)? dictionary, string type)
        {
            var dictionaryStoredSize = 0;
            var dictionaryRawSize = 0;
            if (dictionary is { } entries)
            {
                var dictionaryBody = ParquetPlain.Encode(type, entries.Values);
                var dictionaryEncoded = Compress(dictionaryBody);
                var dictionaryPage = new WriteCompact();
                dictionaryPage.Int(1, WriteValue2);
                dictionaryPage.Int(WriteValue2, dictionaryBody.Length);
                dictionaryPage.Int(WriteValue3, dictionaryEncoded.Length);
                if (writePageChecksums)
                {
                    dictionaryPage.Int(WriteValue4, unchecked((int)ParquetGzip.Checksum(dictionaryEncoded)));
                }

                var dictionaryHeader = new WriteCompact();
                dictionaryHeader.Int(1, entries.Values.Length);
                dictionaryHeader.Int(WriteValue2, 0);
                dictionaryPage.Struct(WriteValue7, dictionaryHeader.Finish());
                var dictionaryBytes = dictionaryPage.Finish();
                dictionaryStoredSize = dictionaryBytes.Length + dictionaryEncoded.Length;
                dictionaryRawSize = dictionaryBytes.Length + dictionaryBody.Length;
                await Emit(dictionaryBytes);
                await Emit(dictionaryEncoded);
            }

            return (dictionaryStoredSize, dictionaryRawSize);
        }

        /// <summary>Writes one column chunk.</summary>
        /// <param name="i">Column index.</param>
        /// <returns>Chunk metadata and raw size.</returns>
        private async ValueTask<(byte[] Chunk, long RawSize)> WriteColumn(int i)
        {
            var c = columns[i];
            var type = WriteType(c.Value);
            var dictionary = dictionaryEncoding && c.Value == typeof(string) ? WriteDictionary(_batch, i) : null;
            var body = dictionary is null ? WriteBody(_batch, i, type.Name) : dictionary.Value.Body;
            var dictionaryOffset = _position;
            var (dictionaryStoredSize, dictionaryRawSize) = await EmitDictionary(dictionary, type.Name);
            var encoded = Compress(body);
            var page = new WriteCompact();
            page.Int(1, 0);
            page.Int(WriteValue2, body.Length);
            page.Int(WriteValue3, encoded.Length);
            if (writePageChecksums)
            {
                page.Int(WriteValue4, unchecked((int)ParquetGzip.Checksum(encoded)));
            }

            var data = new WriteCompact();
            data.Int(1, _batch.Count);
            data.Int(WriteValue2, dictionary is null ? 0 : WriteValue8);
            data.Int(WriteValue3, WriteValue3);
            data.Int(WriteValue4, WriteValue3);
            page.Struct(WriteValue5, data.Finish());
            var header = page.Finish();
            var offset = _position;
            var length = header.Length + encoded.Length;
            await Emit(header);
            await Emit(encoded);
            var rawSize = header.Length + body.Length + dictionaryRawSize;
            var meta = new WriteCompact();
            meta.Int(1, type.Id);
            meta.List(WriteValue2, WriteValue5, dictionary is null ? [WriteNumber(0), WriteNumber(WriteValue3)] : [WriteNumber(0), WriteNumber(WriteValue3), WriteNumber(WriteValue8)]);
            meta.List(WriteValue3, WriteValue8, [WriteString(c.Key)]);
            const int ZstandardWireCodec = 6;
            const int Lz4RawWireCodec = 7;
            meta.Int(WriteValue4, compression switch
            {
                ParquetCompression.Brotli => WriteValue4,
                ParquetCompression.Zstandard => ZstandardWireCodec,
                ParquetCompression.Lz4Raw => Lz4RawWireCodec,
                _ => (int)compression,
            });
            meta.Int(WriteValue5, _batch.Count, true);
            meta.Int(WriteValue6, header.Length + body.Length + dictionaryRawSize, true);
            meta.Int(WriteValue7, length + dictionaryStoredSize, true);
            meta.Int(WriteValue9, offset, true);
            if (dictionary is not null)
            {
                const int DictionaryPageOffsetField = 11;
                meta.Int(DictionaryPageOffsetField, dictionaryOffset, true);
            }

            var chunk = new WriteCompact();
            chunk.Int(WriteValue2, offset, true);
            chunk.Struct(WriteValue3, meta.Finish());
            return (chunk.Finish(), rawSize);
        }

        /// <summary>Writes one row group.</summary>
        /// <returns>Write completion.</returns>
        private async ValueTask Flush()
        {
            var chunks = new List<byte[]>();
            long size = 0;
            for (var i = 0; i < columns.Length; i++)
            {
                var (chunk, rawSize) = await WriteColumn(i);
                chunks.Add(chunk);
                size += rawSize;
            }

            var group = new WriteCompact();
            group.List(1, WriteValue12, chunks);
            group.Int(WriteValue2, size, true);
            group.Int(WriteValue3, _batch.Count, true);
            _groups.Add(group.Finish());
            _batch.Clear();
        }

        /// <summary>Writes final schema and metadata.</summary>
        /// <param name="count">Total row count.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask Footer(long count)
        {
            var elements = new List<byte[]>();
            var root = new WriteCompact();
            root.Binary(WriteValue4, "schema");
            root.Int(WriteValue5, columns.Length);
            elements.Add(root.Finish());
            foreach (var c in columns)
            {
                var element = new WriteCompact();
                element.Int(1, WriteType(c.Value).Id);
                if (c.Value == typeof(Guid))
                {
                    element.Int(WriteValue2, Logical16);
                }

                element.Int(WriteValue3, 1);
                element.Binary(WriteValue4, c.Key);
                if (c.Value == typeof(string))
                {
                    element.Int(WriteValue6, 0);
                }

                WriteLogicalAnnotation(element, c.Value);
                elements.Add(element.Finish());
            }

            var footer = new WriteCompact();
            footer.Int(1, 1);
            footer.List(WriteValue2, WriteValue12, elements);
            footer.Int(WriteValue3, count, true);
            footer.List(WriteValue4, WriteValue12, _groups);
            var bytes = footer.Finish();
            await Emit(bytes);
            var trailer = new byte[WriteValue8];
            BinaryPrimitives.WriteInt32LittleEndian(trailer, bytes.Length);
            "PAR1"u8.CopyTo(trailer.AsSpan(WriteValue4));
            await Emit(trailer);
        }
    }
}
