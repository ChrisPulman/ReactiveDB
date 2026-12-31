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
        ArgumentNullException.ThrowIfNull(schema);
        WriteValidate(rows, destination, compression);
        var fields = new List<ParquetField>();
        foreach (var column in schema)
        {
            fields.Add(ParquetField.Scalar(column.Key, column.Value));
        }

        if (fields.Count == 0)
        {
            throw new ArgumentException("Schema must contain columns.", nameof(schema));
        }

        return await WritePlannedAsync(rows, [.. fields], destination, (compression, writePageChecksums, dictionaryEncoding, null, 0), WriteDefaultBounds, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Maps supported scalar schema types.</summary>
    /// <param name="type">CLR type.</param>
    /// <returns>Physical type.</returns>
    /// <exception cref="ArgumentException">Unsupported type.</exception>
    /// <exception cref="ArgumentNullException">Null type.</exception>
    internal static (int Id, string Name) WriteType(Type type)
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

    /// <summary>Validates the arguments shared by every stream writer overload.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="compression">Page codec.</param>
    /// <exception cref="ArgumentException">The stream is not writable.</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Unknown codec.</exception>
    private static void WriteValidate(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, Stream destination, ParquetCompression compression)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("Stream must be writable.", nameof(destination));
        }

        if (!Enum.IsDefined(compression))
        {
            throw new ArgumentOutOfRangeException(nameof(compression));
        }
    }

    /// <summary>Plans validated fields and writes the file.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="fields">Validated top-level fields.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="options">Page codec, checksum and dictionary choices.</param>
    /// <param name="bounds">Maximum buffered rows per group and size bounds.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <param name="settings">Optional encryption credentials, data page version and codec level.</param>
    /// <returns>Written row count.</returns>
    private static async ValueTask<long> WritePlannedAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        ParquetField[] fields,
        Stream destination,
        (ParquetCompression Compression, bool Checksums, bool Dictionary, List<byte[]>? Metadata, int BloomBytes) options,
        (int Rows, ParquetWriteLimits Limits) bounds,
        CancellationToken cancellationToken,
        (ParquetEncryptionWriteOptions? Encryption, int Version, int? Level) settings = default)
    {
        var leaves = new List<WriteLeaf>();
        var nodes = new WriteNode[fields.Length];
        for (var index = 0; index < fields.Length; index++)
        {
            var required = fields[index].IsRequired;
            nodes[index] = WritePlan(fields[index], [], (0, required ? 0 : 1, required), leaves);
        }

        WriteSchemaLimits(nodes, leaves);
        using var compressor = options.Compression == ParquetCompression.Zstandard ? new ParquetZstandard.Encoder(settings.Level) : null;
        using var crypto = settings.Encryption is null ? null : new WriteEncryption(settings.Encryption, leaves);
        var writer = new WriteOutput(nodes, [.. leaves], destination, options, (compressor, crypto), (bounds.Rows, bounds.Limits, settings.Version, settings.Level), cancellationToken);
        return await writer.Run(rows).ConfigureAwait(false);
    }

    /// <summary>Computes the bit width of a positive level maximum.</summary>
    /// <param name="maximum">Level maximum.</param>
    /// <returns>Bit width.</returns>
    private static int WriteBitWidth(int maximum) => (sizeof(int) * WriteValue8) - int.LeadingZeroCount(maximum);

    /// <summary>Builds a dictionary only for repeated nonnull string values.</summary>
    /// <param name="leaf">Buffered string leaf.</param>
    /// <param name="limit">Largest dictionary in bytes.</param>
    /// <returns>Dictionary and indices, or null for plain encoding.</returns>
    private static WriteDictionaryPage? WriteDictionary(WriteLeaf leaf, int limit)
    {
        var lookup = new Dictionary<string, uint>(StringComparer.Ordinal);
        var values = new List<object>();
        var indices = new uint[leaf.Values.Count];
        long size = 0;
        for (var index = 0; index < indices.Length; index++)
        {
            var text = (string)leaf.Values[index];
            if (!lookup.TryGetValue(text, out var id))
            {
                size += leaf.Measure(text);
                if (size > limit)
                {
                    return null;
                }

                id = (uint)values.Count;
                lookup.Add(text, id);
                values.Add(Encoding.UTF8.GetBytes(text));
            }

            indices[index] = id;
        }

        if (values.Count == indices.Length)
        {
            return null;
        }

        var width = 0;
        for (var maximum = values.Count - 1; maximum > 0; maximum >>= 1)
        {
            width++;
        }

        return new(values.ToArray(), indices, width);
    }

    /// <summary>Serializes a column path as compact strings.</summary>
    /// <param name="path">Schema path.</param>
    /// <returns>Encoded list items.</returns>
    private static List<byte[]> WritePath(string[] path)
    {
        var items = new List<byte[]>(path.Length);
        foreach (var segment in path)
        {
            items.Add(WriteString(segment));
        }

        return items;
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
    /// <param name="nodes">Planned top-level fields.</param>
    /// <param name="leaves">Planned physical leaves in schema preorder.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="options">Page codec, checksum and dictionary choices.</param>
    /// <param name="runtime">Optional compressor and encryption state.</param>
    /// <param name="bounds">Maximum buffered rows per group and size bounds.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    private sealed partial class WriteOutput(
        WriteNode[] nodes,
        WriteLeaf[] leaves,
        Stream destination,
        (ParquetCompression Compression, bool Checksums, bool Dictionary, List<byte[]>? Metadata, int BloomBytes) options,
        (ParquetZstandard.Encoder? Compressor, WriteEncryption? Crypto) runtime,
        (int Rows, ParquetWriteLimits Limits, int Version, int? Level) bounds,
        CancellationToken cancellationToken)
    {
        /// <summary>Accumulated row group metadata.</summary>
        private readonly List<byte[]> _groups = [];

        /// <summary>Encoded bytes of the row group metadata.</summary>
        private long _metadata;

        /// <summary>Rows in the current row group.</summary>
        private int _rows;

        /// <summary>Current file _position.</summary>
        private long _position;

        /// <summary>Consumes and writes the row source.</summary>
        /// <param name="rows">Input rows.</param>
        /// <returns>Written row count.</returns>
        internal async ValueTask<long> Run(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
        {
            long count = 0;
            await Emit(runtime.Crypto?.EncryptFooter == true ? "PARE"u8.ToArray() : "PAR1"u8.ToArray());
            await using var enumerator = rows.GetAsyncEnumerator(cancellationToken);
            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            {
                var row = enumerator.Current;
                cancellationToken.ThrowIfCancellationRequested();
                ArgumentNullException.ThrowIfNull(row);
                foreach (var node in nodes)
                {
                    _ = row.TryGetValue(node.Field.Name, out var value);
                    WriteShred(node, value, 0, leaves);
                }

                _rows++;
                count++;
                var buffered = WriteBuffered(leaves);
                if (_rows > 1 && buffered > bounds.Limits.Group)
                {
                    await FlushPrevious();
                    buffered = WriteBuffered(leaves);
                }

                if (_rows == bounds.Rows || buffered > bounds.Limits.Group)
                {
                    await Flush();
                }
            }

            if (_rows != 0)
            {
                await Flush();
            }

            await Footer(count);
            return count;
        }

        /// <summary>Emits bytes and advances the file _position.</summary>
        /// <param name="bytes">Bytes to emit.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask Emit(ReadOnlyMemory<byte> bytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await destination.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            _position += bytes.Length;
        }

        /// <summary>Encrypts one column module with its row-group identity.</summary>
        /// <param name="bytes">Plain module.</param>
        /// <param name="module">Module kind.</param>
        /// <param name="column">Column ordinal.</param>
        /// <param name="page">Data page ordinal in the column chunk.</param>
        /// <returns>Stored module.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private byte[] Protect(byte[] bytes, ParquetModule module, int column, int page = 0) =>
            runtime.Crypto is null ? bytes : runtime.Crypto.Protect(bytes, module, (_groups.Count, column, page));

        /// <summary>Compresses one dictionary body with the selected page codec.</summary>
        /// <param name="body">Plain page body.</param>
        /// <returns>Stored bytes.</returns>
        private byte[] Compress(byte[] body) => options.Compression switch
        {
            ParquetCompression.Zstandard => runtime.Compressor!.Compress(body),
            ParquetCompression.Brotli => ParquetBrotli.Compress(body, bounds.Level),
            ParquetCompression.Lz4Raw => ParquetLz4.Compress(body),
            ParquetCompression.Gzip => ParquetGzip.Compress(body, bounds.Level),
            ParquetCompression.Snappy => ParquetSnappyEncoder.Compress(body),
            _ => body,
        };

        /// <summary>Writes an optional dictionary page.</summary>
        /// <param name="dictionary">Dictionary values and data.</param>
        /// <param name="type">Physical type.</param>
        /// <param name="column">Column ordinal.</param>
        /// <returns>Stored and raw sizes.</returns>
        private async ValueTask<(long Stored, long Raw)> EmitDictionary(WriteDictionaryPage? dictionary, string type, int column)
        {
            var dictionaryStoredSize = 0;
            var dictionaryRawSize = 0;
            if (dictionary is not null)
            {
                var dictionaryBody = ParquetPlain.Encode(type, dictionary.Values);
                var dictionaryEncoded = Protect(Compress(dictionaryBody), ParquetModule.DictionaryPage, column);
                var dictionaryPage = new WriteCompact();
                dictionaryPage.Int(1, WriteValue2);
                dictionaryPage.Int(WriteValue2, dictionaryBody.Length);
                dictionaryPage.Int(WriteValue3, dictionaryEncoded.Length);
                if (options.Checksums)
                {
                    dictionaryPage.Int(WriteValue4, unchecked((int)ParquetGzip.Checksum(dictionaryEncoded)));
                }

                var dictionaryHeader = new WriteCompact();
                dictionaryHeader.Int(1, dictionary.Values.Length);
                dictionaryHeader.Int(WriteValue2, 0);
                dictionaryPage.Struct(WriteValue7, dictionaryHeader.Finish());
                var dictionaryBytes = Protect(dictionaryPage.Finish(), ParquetModule.DictionaryPageHeader, column);
                dictionaryStoredSize = dictionaryBytes.Length + dictionaryEncoded.Length;
                dictionaryRawSize = dictionaryBytes.Length + dictionaryBody.Length;
                await Emit(dictionaryBytes);
                await Emit(dictionaryEncoded);
            }

            return (dictionaryStoredSize, dictionaryRawSize);
        }

        /// <summary>Writes one column chunk.</summary>
        /// <param name="leaf">Buffered leaf.</param>
        /// <param name="column">Column ordinal.</param>
        /// <returns>Chunk metadata and raw size.</returns>
        private async ValueTask<(byte[] Chunk, long RawSize)> WriteColumn(WriteLeaf leaf, int column)
        {
            if (leaf.Definitions.Count > bounds.Limits.Values)
            {
                throw WriteRowTooLarge(leaf, $"has a row with {leaf.Definitions.Count} values. The limit is {bounds.Limits.Values} values");
            }

            var type = leaf.Physical;
            var dictionary = options.Dictionary && leaf.Field.ClrType == typeof(string) ? WriteDictionary(leaf, bounds.Limits.PageSplit) : null;
            var levelCount = leaf.Definitions.Count;
            var dictionaryOffset = _position;
            var dictionarySize = await EmitDictionary(dictionary, type.Name, column);
            var offset = _position;
            var (storedSize, rawSize) = await EmitPages(leaf, column, dictionary, dictionarySize);
            var meta = new WriteCompact();
            meta.Int(1, type.Id);
            meta.List(WriteValue2, WriteValue5, dictionary is null ? [WriteNumber(0), WriteNumber(WriteValue3)] : [WriteNumber(0), WriteNumber(WriteValue3), WriteNumber(WriteValue8)]);
            meta.List(WriteValue3, WriteValue8, WritePath(leaf.Path));
            const int ZstandardWireCodec = 6;
            const int Lz4RawWireCodec = 7;
            meta.Int(WriteValue4, options.Compression switch
            {
                ParquetCompression.Brotli => WriteValue4,
                ParquetCompression.Zstandard => ZstandardWireCodec,
                ParquetCompression.Lz4Raw => Lz4RawWireCodec,
                _ => (int)options.Compression,
            });
            meta.Int(WriteValue5, levelCount, true);
            meta.Int(WriteValue6, rawSize, true);
            meta.Int(WriteValue7, storedSize, true);
            meta.Int(WriteValue9, offset, true);
            if (dictionary is not null)
            {
                const int DictionaryPageOffsetField = 11;
                meta.Int(DictionaryPageOffsetField, dictionaryOffset, true);
            }

            WriteSignedStatistics(meta, leaf);
            await EmitBloomAsync(meta, leaf, column).ConfigureAwait(false);
            var chunk = ColumnChunk(meta.Finish(), offset, leaf.Path, column);
            leaf.Clear();
            return (chunk, rawSize);
        }

        /// <summary>Writes the data pages of one column chunk.</summary>
        /// <param name="leaf">Buffered leaf.</param>
        /// <param name="column">Column ordinal.</param>
        /// <param name="dictionary">Dictionary of the chunk, or null for plain values.</param>
        /// <param name="size">Stored and raw sizes of the dictionary page.</param>
        /// <returns>Stored and raw sizes of the chunk.</returns>
        /// <exception cref="ArgumentException">A value or a row needs more space than the reader accepts.</exception>
        private async ValueTask<(long Stored, long Raw)> EmitPages(WriteLeaf leaf, int column, WriteDictionaryPage? dictionary, (long Stored, long Raw) size)
        {
            var limits = bounds.Limits;
            var page = default(WritePage);
            for (var ordinal = 0; page.End < leaf.Definitions.Count; ordinal++)
            {
                page = WriteNextPage(leaf, page, dictionary is not null, limits, bounds.Version == WriteValue2);
                var body = WriteBody(leaf, page, dictionary, limits.Page, bounds.Version == WriteValue2);
                var levels = bounds.Version == WriteValue2 ? WriteVersion2Body(leaf, page, body) : default;
                if (bounds.Version == WriteValue2)
                {
                    body = levels.Body;
                }

                var compressed = bounds.Version == WriteValue2 ? CompressVersion2(body, levels.Repetition + levels.Definition) : Compress(body);
                if (compressed.Length > limits.Page)
                {
                    throw WritePageTooLarge(leaf, compressed.Length, limits.Page, bounds.Version == WriteValue2);
                }

                var encoded = Protect(compressed, ParquetModule.DataPage, column, ordinal);
                var header = bounds.Version == WriteValue2
                    ? DataPageHeaderVersion2(body.Length, encoded, page.End - page.Entry, dictionary is not null, levels, (column, ordinal))
                    : DataPageHeader(body.Length, encoded, page.End - page.Entry, dictionary is not null, (column, ordinal));
                size = (size.Stored + header.Length + encoded.Length, size.Raw + header.Length + body.Length);
                if (size.Stored > limits.Chunk)
                {
                    throw WriteRowTooLarge(leaf, $"has a row that needs at least {size.Stored} stored bytes. The limit is {limits.Chunk} bytes");
                }

                await Emit(header);
                await Emit(encoded);
            }

            return size;
        }

        /// <summary>Serializes a data page header.</summary>
        /// <param name="rawLength">Uncompressed body length.</param>
        /// <param name="encoded">Stored body.</param>
        /// <param name="levelCount">Number of values.</param>
        /// <param name="dictionary">Whether values use dictionary indices.</param>
        /// <param name="location">Column and data page ordinals.</param>
        /// <returns>Stored header.</returns>
        private byte[] DataPageHeader(int rawLength, byte[] encoded, int levelCount, bool dictionary, (int Column, int Page) location)
        {
            var page = new WriteCompact();
            page.Int(1, 0);
            page.Int(WriteValue2, rawLength);
            page.Int(WriteValue3, encoded.Length);
            if (options.Checksums)
            {
                page.Int(WriteValue4, unchecked((int)ParquetGzip.Checksum(encoded)));
            }

            var data = new WriteCompact();
            data.Int(1, levelCount);
            data.Int(WriteValue2, dictionary ? WriteValue8 : 0);
            data.Int(WriteValue3, WriteValue3);
            data.Int(WriteValue4, WriteValue3);
            page.Struct(WriteValue5, data.Finish());
            return Protect(page.Finish(), ParquetModule.DataPageHeader, location.Column, location.Page);
        }

        /// <summary>Serializes a column chunk and protects its metadata.</summary>
        /// <param name="metadata">Serialized column metadata.</param>
        /// <param name="offset">Data page offset.</param>
        /// <param name="path">Physical schema path.</param>
        /// <param name="column">Column ordinal.</param>
        /// <returns>Serialized column chunk.</returns>
        private byte[] ColumnChunk(byte[] metadata, long offset, string[] path, int column)
        {
            var chunk = new WriteCompact();
            chunk.Int(WriteValue2, offset, true);
            if (runtime.Crypto is null)
            {
                chunk.Struct(WriteValue3, metadata);
            }
            else
            {
                var columnCrypto = runtime.Crypto.ColumnMetadata(column, path);
                if (runtime.Crypto.EncryptFooter && !runtime.Crypto.HasColumnKey(column))
                {
                    chunk.Struct(WriteValue3, metadata);
                }

                chunk.Struct(WriteValue8, columnCrypto);
                if (!runtime.Crypto.EncryptFooter || runtime.Crypto.HasColumnKey(column))
                {
                    chunk.Bytes(WriteValue9, Protect(metadata, ParquetModule.ColumnMetadata, column));
                }
            }

            return chunk.Finish();
        }

        /// <summary>Appends an uncompressed split-block filter outside the encoded page sizes.</summary>
        /// <param name="metadata">Column metadata to extend.</param>
        /// <param name="leaf">Physical values in this row group.</param>
        /// <param name="column">Column ordinal.</param>
        /// <returns>Completion of the filter write.</returns>
        private async ValueTask EmitBloomAsync(WriteCompact metadata, WriteLeaf leaf, int column)
        {
            if (options.BloomBytes == 0 || leaf.Physical.Id == 0)
            {
                return;
            }

            var filter = WriteBloom(leaf, options.BloomBytes, cancellationToken);
            var header = Protect(WriteBloomHeader(options.BloomBytes), ParquetModule.BloomHeader, column);
            var blocks = runtime.Crypto is null ? filter.Blocks : Protect(filter.Blocks.ToArray(), ParquetModule.BloomBitset, column).AsMemory();
            metadata.Int(BloomOffsetField, _position, true);
            metadata.Int(BloomLengthField, header.Length + blocks.Length);
            await Emit(header).ConfigureAwait(false);
            await Emit(blocks).ConfigureAwait(false);
        }

        /// <summary>Writes the buffered rows without the last one, which starts the next group.</summary>
        /// <returns>Write completion.</returns>
        private async ValueTask FlushPrevious()
        {
            var held = Array.ConvertAll(leaves, static leaf => leaf.TakeRow());
            _rows--;
            await Flush();
            for (var column = 0; column < leaves.Length; column++)
            {
                foreach (var (repetition, definition, value) in held[column])
                {
                    leaves[column].Add(repetition, definition, value);
                }
            }

            _rows = 1;
        }

        /// <summary>Rejects metadata that the reader cannot load. Growth is checked after each group, so a long export fails early.</summary>
        /// <param name="size">Metadata bytes.</param>
        /// <exception cref="InvalidOperationException">The footer is too large.</exception>
        private void CheckFooter(long size)
        {
            if (size > bounds.Limits.Footer || _groups.Count > bounds.Limits.Groups)
            {
                throw new InvalidOperationException(
                    $"The Parquet file needs too much metadata. The limits are {bounds.Limits.Footer} footer bytes and {bounds.Limits.Groups} row groups. "
                    + "Increase the row group size or write more files.");
            }
        }

        /// <summary>Writes one row group.</summary>
        /// <returns>Write completion.</returns>
        private async ValueTask Flush()
        {
            var chunks = new List<byte[]>();
            long size = 0;
            for (var column = 0; column < leaves.Length; column++)
            {
                var (chunk, rawSize) = await WriteColumn(leaves[column], column);
                chunks.Add(chunk);
                size += rawSize;
            }

            var group = new WriteCompact();
            group.List(1, WriteValue12, chunks);
            group.Int(WriteValue2, size, true);
            group.Int(WriteValue3, _rows, true);
            var encoded = group.Finish();
            _groups.Add(encoded);
            _metadata += encoded.Length;
            _rows = 0;
            CheckFooter(_metadata);
        }

        /// <summary>Writes final schema and metadata.</summary>
        /// <param name="count">Total row count.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask Footer(long count)
        {
            var elements = new List<byte[]>();
            var root = new WriteCompact();
            root.Binary(WriteValue4, "schema");
            root.Int(WriteValue5, nodes.Length);
            elements.Add(root.Finish());
            foreach (var node in nodes)
            {
                WriteElements(node, elements);
            }

            var footer = new WriteCompact();
            footer.Int(1, 1);
            footer.List(WriteValue2, WriteValue12, elements);
            footer.Int(WriteValue3, count, true);
            footer.List(WriteValue4, WriteValue12, _groups);
            if (options.Metadata is { Count: > 0 } metadata)
            {
                footer.List(WriteValue5, WriteValue12, metadata);
            }

            WriteSignedColumnOrders(footer, leaves);
            if (runtime.Crypto is { EncryptFooter: false })
            {
                footer.Struct(WriteValue8, runtime.Crypto.AlgorithmMetadata);
                footer.Bytes(WriteValue9, runtime.Crypto.FooterKeyMetadata);
            }

            var bytes = footer.Finish();
            if (runtime.Crypto is not null)
            {
                bytes = runtime.Crypto.Footer(bytes);
            }

            CheckFooter(bytes.Length);
            await Emit(bytes);
            var trailer = new byte[WriteValue8];
            BinaryPrimitives.WriteInt32LittleEndian(trailer, bytes.Length);
            (runtime.Crypto?.EncryptFooter == true ? "PARE"u8 : "PAR1"u8).CopyTo(trailer.AsSpan(WriteValue4));
            await Emit(trailer);
        }
    }
}
