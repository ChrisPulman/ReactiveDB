// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Arrow IPC stream and file writing.</summary>
public static partial class ArrowIpc
{
    /// <summary>Maximum rows per written record batch.</summary>
    private const int WriteBatchRows = 4096;

    /// <summary>Width of an IPC file Block struct.</summary>
    private const int BlockSize = 24;

    /// <summary>Words in a FieldNode or Buffer struct.</summary>
    private const int PairWords = 2;

    /// <summary>Leading and trailing file magic, padded to eight bytes at the start.</summary>
    private static readonly byte[] FileMagicBytes = "ARROW1\0\0"u8.ToArray();

    /// <summary>Little-endian continuation marker and zero message length.</summary>
    private static readonly byte[] EndMarker = [.. BitConverter.GetBytes(Continuation), 0, 0, 0, 0];

    /// <summary>Supported column types with their Arrow type, byte width and signedness.</summary>
    private static readonly Dictionary<Type, (byte Kind, int Width, bool Signed)> WriteTypes = new()
    {
        [typeof(sbyte)] = (IntType, sizeof(sbyte), true),
        [typeof(byte)] = (IntType, sizeof(byte), false),
        [typeof(short)] = (IntType, sizeof(short), true),
        [typeof(ushort)] = (IntType, sizeof(ushort), false),
        [typeof(int)] = (IntType, sizeof(int), true),
        [typeof(uint)] = (IntType, sizeof(uint), false),
        [typeof(long)] = (IntType, sizeof(long), true),
        [typeof(ulong)] = (IntType, sizeof(ulong), false),
        [typeof(Half)] = (FloatingPointType, HalfWidth, false),
        [typeof(float)] = (FloatingPointType, sizeof(float), false),
        [typeof(double)] = (FloatingPointType, sizeof(double), false),
        [typeof(bool)] = (BoolType, ArrowIpcField.BooleanWidth, false),
        [typeof(string)] = (Utf8Type, ArrowIpcField.Utf8Width, false),
        [typeof(byte[])] = (BinaryType, ArrowIpcField.BinaryWidth, false),
        [typeof(DateOnly)] = (DateType, sizeof(int), true),
        [typeof(TimeOnly)] = (TimeType, sizeof(long), true),
        [typeof(DateTime)] = (TimestampType, sizeof(long), true),
        [typeof(DateTimeOffset)] = (TimestampType, sizeof(long), true),
        [typeof(ArrowDecimalValue)] = (DecimalType, 0, true),
        [typeof(ArrowYearMonthInterval)] = (IntervalType, sizeof(int), true),
        [typeof(ArrowDayTimeInterval)] = (IntervalType, sizeof(long), true),
        [typeof(ArrowMonthDayNanosecondInterval)] = (IntervalType, sizeof(long) * PairWords, true),
        [typeof(DBNull)] = (NullType, 0, false),
        [typeof(TimeSpan)] = (DurationType, sizeof(long), true),
    };

    /// <summary>Writes rows as an Arrow IPC stream: a schema message, record batches and the end-of-stream marker.</summary>
    /// <param name="rows">Input rows, such as query results.</param>
    /// <param name="schema">Ordered column names and exact CLR types: signed or unsigned integers, Half, float, double, bool, string or byte[].</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, or the schema or a value is invalid.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteStreamAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        CancellationToken cancellationToken) => WriteIpcAsync(rows, schema, destination, false, cancellationToken);

    /// <summary>Writes rows as an Arrow IPC file: magic, the stream format, a footer with record batch blocks and trailing magic.</summary>
    /// <param name="rows">Input rows, such as query results.</param>
    /// <param name="schema">Ordered column names and exact CLR types: signed or unsigned integers, Half, float, double, bool, string or byte[].</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, or the schema or a value is invalid.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteFileAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        CancellationToken cancellationToken) => WriteIpcAsync(rows, schema, destination, true, cancellationToken);

    /// <summary>Validates arguments and writes the stream or file format.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Column schema.</param>
    /// <param name="destination">Writable stream.</param>
    /// <param name="file">Whether to write the file format.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <param name="decimalTypes">Optional explicit decimal metadata.</param>
    /// <param name="options">Optional compression and dictionary policy.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, or the schema or a value is invalid.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    private static async ValueTask<long> WriteIpcAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        bool file,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, ArrowDecimalType>? decimalTypes = null,
        (byte? Codec, ArrowDictionaryEncoding? Encoding) options = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("Stream must be writable.", nameof(destination));
        }

        var columns = new List<KeyValuePair<string, Type>>();
        foreach (var column in schema)
        {
            ArgumentException.ThrowIfNullOrEmpty(column.Key, nameof(schema));
            columns.Add(WriteTypes.ContainsKey(column.Value) ? column : throw new ArgumentException("Unsupported schema type.", nameof(schema)));
        }

        if (columns.Count == 0)
        {
            throw new ArgumentException("Schema must contain columns.", nameof(schema));
        }

        var output = new WriteOutput([.. columns], destination, cancellationToken, ResolveDecimals(columns, decimalTypes), options.Encoding);
        return await output.Run(rows, file, options.Codec).ConfigureAwait(false);
    }

    /// <summary>Creates the schema table.</summary>
    /// <param name="columns">Validated columns.</param>
    /// <param name="fields">Original fields when exporting a managed batch.</param>
    /// <param name="compress">Announce per-buffer compression.</param>
    /// <param name="dictionaries">Bound dictionary columns.</param>
    /// <returns>The schema table.</returns>
    private static SortedDictionary<int, object> WriteSchema(
        KeyValuePair<string, Type>[] columns,
        ArrowIpcField[]? fields = null,
        byte? compress = null,
        DictionaryColumn?[]? dictionaries = null)
    {
        var schemaFields = new SortedDictionary<int, object>[columns.Length];
        for (var index = 0; index < schemaFields.Length; index++)
        {
            schemaFields[index] = WriteSchemaField(columns[index].Key, columns[index].Value, fields is null ? default : fields[index], false);
        }

        SetDictionaryTypes(schemaFields, dictionaries);
        return SchemaTable(schemaFields, compress);
    }

    /// <summary>Advertises the optional compressed-body feature in both file and stream schemas.</summary>
    /// <param name="schemaFields">Ordered fields.</param>
    /// <param name="compress">Enable compressed buffers.</param>
    /// <returns>Schema metadata.</returns>
    private static SortedDictionary<int, object> SchemaTable(SortedDictionary<int, object>[] schemaFields, byte? compress)
    {
        var schema = new SortedDictionary<int, object> { [SchemaEndiannessField] = (short)0, [SchemaFieldsField] = schemaFields };
        if (compress.HasValue)
        {
            const int featuresField = 3;
            const long compressedBody = 2;
            schema[featuresField] = new ArrowFlatStructs(1, [compressedBody]);
        }

        return schema;
    }

    /// <summary>Builds a time descriptor or an empty descriptor for simple values.</summary>
    /// <param name="kind">Arrow field tag.</param>
    /// <returns>Type-specific schema attributes.</returns>
    private static SortedDictionary<int, object> TemporalMetadata(byte kind)
    {
        if (kind == DateType)
        {
            return new() { [0] = (short)0 };
        }

        if (kind == TimeType)
        {
            return new() { [0] = NanosecondUnit, [1] = sizeof(long) * BitsPerByte };
        }

        return kind is TimestampType or DurationType ? new() { [0] = MicrosecondUnit } : [];
    }

    /// <summary>Emits the column validity bitmap when nulls are present.</summary>
    /// <param name="values">Column values.</param>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer descriptors.</param>
    /// <param name="bitmapLength">Number of bytes in a full bitmap.</param>
    /// <returns>The number of null cells.</returns>
    private static long WriteValidity(ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers, out int bitmapLength)
    {
        bitmapLength = BitmapBytes(values.Length);
        var nulls = 0L;
        foreach (var value in values)
        {
            if (value is null)
            {
                nulls++;
            }
        }

        var validity = ReserveBuffer(body, buffers, nulls == 0 ? 0 : bitmapLength);
        if (nulls != 0)
        {
            for (var row = 0; row < values.Length; row++)
            {
                if (values[row] is not null)
                {
                    validity[row / BitsPerByte] |= (byte)(1 << (row % BitsPerByte));
                }
            }
        }

        return nulls;
    }

    /// <summary>Encodes one column into body buffers and returns its null count.</summary>
    /// <param name="values">Column values.</param>
    /// <param name="type">Exact column type.</param>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer offset and length words.</param>
    /// <param name="field">Original field metadata for managed batch exports.</param>
    /// <returns>The null count.</returns>
    private static long WriteColumn(ReadOnlySpan<object?> values, Type type, MemoryStream body, List<long> buffers, in ArrowIpcField field = default)
    {
        var (kind, width, _) = WriteTypes[type];
        if (kind == NullType)
        {
            return values.Length;
        }

        var nulls = WriteValidity(values, body, buffers, out var bitmapLength);
        if (kind == BoolType)
        {
            WriteBooleanValues(values, body, buffers, bitmapLength);
            return nulls;
        }

        if (field.IsView)
        {
            WriteViewValues(values, body, buffers);
        }
        else if (field.DecimalType is { } decimalType)
        {
            WriteDecimals(values, body, buffers, decimalType);
        }
        else if (kind == IntervalType)
        {
            WriteIntervals(values, body, buffers, IntervalCode(width));
        }
        else if (field.FixedBinaryWidth is int binaryWidth)
        {
            WriteFixedBinary(values, body, buffers, binaryWidth);
        }
        else if (width < 0)
        {
            WriteVariable(values, body, buffers, field.LargeOffsets);
        }
        else
        {
            var data = ReserveBuffer(body, buffers, checked(values.Length * width));
            for (var row = 0; row < values.Length; row++)
            {
                WriteScalar(data.Slice(row * width, width), values[row]);
            }
        }

        return nulls;
    }

    /// <summary>Packs Boolean slots into the Arrow value bitmap.</summary>
    /// <param name="values">Boolean slots.</param>
    /// <param name="body">Output body.</param>
    /// <param name="buffers">Buffer descriptors.</param>
    /// <param name="bitmapLength">Size in bytes.</param>
    private static void WriteBooleanValues(ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers, int bitmapLength)
    {
        var bits = ReserveBuffer(body, buffers, bitmapLength);
        for (var row = 0; row < values.Length; row++)
        {
            bits[row / BitsPerByte] |= values[row] is true ? (byte)(1 << (row % BitsPerByte)) : (byte)0;
        }
    }

    /// <summary>Writes one little-endian fixed-width value; nulls leave zero bytes.</summary>
    /// <param name="target">Value slot.</param>
    /// <param name="value">Value or null.</param>
    private static void WriteScalar(Span<byte> target, object? value)
    {
        var bits = value switch
        {
            sbyte number => unchecked((ulong)number),
            byte number => number,
            short number => unchecked((ulong)number),
            ushort number => number,
            int number => unchecked((ulong)number),
            uint number => number,
            long number => unchecked((ulong)number),
            ulong number => number,
            Half number => BitConverter.HalfToUInt16Bits(number),
            float number => BitConverter.SingleToUInt32Bits(number),
            double number => BitConverter.DoubleToUInt64Bits(number),
            DateOnly date => unchecked((ulong)(date.DayNumber - DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber)),
            TimeOnly time => (ulong)(time.Ticks * NanosPerTick),
            DateTime timestamp => unchecked((ulong)WriteTimestamp(timestamp)),
            DateTimeOffset timestamp => unchecked((ulong)WriteMicroseconds(timestamp.UtcTicks - DateTime.UnixEpoch.Ticks)),
            TimeSpan duration => unchecked((ulong)WriteMicroseconds(duration.Ticks)),
            _ => 0UL,
        };
        Span<byte> word = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(word, bits);
        word[..target.Length].CopyTo(target);
    }

    /// <summary>Appends an eight-byte aligned buffer and records its offset and length.</summary>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer offset and length words.</param>
    /// <param name="size">Unpadded byte count.</param>
    /// <returns>Zero-initialized storage valid until the next buffer reservation.</returns>
    private static Span<byte> ReserveBuffer(MemoryStream body, List<long> buffers, int size)
    {
        var start = checked((int)body.Length);
        buffers.Add(start);
        buffers.Add(size);
        body.SetLength((body.Length + size + Alignment - 1) & -Alignment);
        body.Position = body.Length;
        return body.GetBuffer().AsSpan(start, size);
    }

    /// <summary>Frames message metadata.</summary>
    /// <param name="headerType">Message header type.</param>
    /// <param name="header">Header table.</param>
    /// <param name="bodyLength">Body length.</param>
    /// <returns>Prefix and padded metadata.</returns>
    private static byte[] WriteMessage(byte headerType, SortedDictionary<int, object> header, long bodyLength)
    {
        var metadata = ArrowFlatWriter.Build(new() { [MessageVersionField] = VersionV5, [MessageHeaderTypeField] = headerType, [MessageHeaderField] = header, [MessageBodyLengthField] = bodyLength });
        var frame = new byte[Alignment + metadata.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, Continuation);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(PrefixSize), metadata.Length);
        metadata.CopyTo(frame, Alignment);
        return frame;
    }

    /// <summary>Builds record metadata with fixed-size node and buffer descriptors.</summary>
    /// <param name="count">Record count.</param>
    /// <param name="nodes">Length and null count pairs.</param>
    /// <param name="buffers">Offset and size pairs.</param>
    /// <param name="length">Aligned body size.</param>
    /// <param name="compressed">Optional body codec.</param>
    /// <param name="dictionary">Optional dictionary identifier and delta flag.</param>
    /// <param name="viewCount">Number of variable-buffer view fields in this message.</param>
    /// <returns>Framed record header.</returns>
    private static byte[] RecordFrame(int count, long[] nodes, long[] buffers, long length, byte? compressed = null, (long Id, bool Delta)? dictionary = null, int viewCount = 0)
    {
        var batch = new SortedDictionary<int, object>
        {
            [BatchLengthField] = (long)count,
            [BatchNodesField] = new ArrowFlatStructs(nodes.Length / PairWords, nodes),
            [BatchBuffersField] = new ArrowFlatStructs(buffers.Length / PairWords, buffers),
        };
        if (viewCount != 0)
        {
            var counts = new long[viewCount];
            Array.Fill(counts, 1L);
            batch[BatchVariadicField] = new ArrowFlatStructs(viewCount, counts);
        }

        if (compressed is { } codec)
        {
            batch[BatchCompressionField] = new SortedDictionary<int, object> { [0] = codec };
        }

        if (dictionary is { } update)
        {
            var header = new SortedDictionary<int, object> { [0] = update.Id, [1] = batch, [DeltaField] = update.Delta };
            return WriteMessage(DictionaryHeader, header, length);
        }

        return WriteMessage(RecordBatchHeader, batch, length);
    }

    /// <summary>Owns the output position, buffered rows and file blocks of one write.</summary>
    /// <param name="columns">Validated columns.</param>
    /// <param name="destination">Writable stream.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <param name="descriptors">Optional decimal declarations for row output.</param>
    /// <param name="encoding">Optional dictionary policy.</param>
    private sealed partial class WriteOutput(
        KeyValuePair<string, Type>[] columns,
        Stream destination,
        CancellationToken cancellationToken,
        ArrowIpcField[]? descriptors = null,
        ArrowDictionaryEncoding? encoding = null)
    {
        /// <summary>Per-export dictionary state, absent on the plain path.</summary>
        private readonly DictionaryColumn?[]? _dictionaries = BindDictionaries(columns, encoding);

        /// <summary>Total number of field nodes including descendants.</summary>
        private readonly int _nodeCount = CountNodes(descriptors, columns.Length, BindDictionaries(columns, encoding));

        /// <summary>Buffered rows of the current batch.</summary>
        private readonly List<object?[]> _batch = [];

        /// <summary>Offset, metadata length and body length words of each record batch.</summary>
        private List<long>? _blocks;

        /// <summary>Current output position.</summary>
        private long _position;

        /// <summary>Writes every row and the closing structures.</summary>
        /// <param name="rows">Input rows.</param>
        /// <param name="file">Whether to write the file format.</param>
        /// <param name="compress">Optional per-buffer codec.</param>
        /// <returns>The number of rows written.</returns>
        internal async ValueTask<long> Run(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, bool file, byte? compress)
        {
            if (file)
            {
                _blocks = [];
                await Emit(FileMagicBytes);
            }

            using var encoder = compress == ZstdCodec ? new ZstdSharp.Compressor() : null;
            await using var packed = compress.HasValue ? new MemoryStream() : null;
            var schema = WriteSchema(columns, descriptors, compress, _dictionaries);
            await Emit(WriteMessage(SchemaHeader, schema, 0));
            long count = 0;
            await using var enumerator = rows.GetAsyncEnumerator(cancellationToken);
            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                _batch.Add(Snapshot(enumerator.Current));
                count++;
                if (_batch.Count == WriteBatchRows)
                {
                    await Flush(encoder, packed);
                }
            }

            if (_batch.Count != 0)
            {
                await Flush(encoder, packed);
            }

            await Emit(EndMarker);
            if (file)
            {
                await Footer(schema);
            }

            return count;
        }

        /// <summary>Validates and copies one row.</summary>
        /// <param name="row">Input row.</param>
        /// <returns>Values in column order.</returns>
        /// <exception cref="ArgumentException">A value does not match its column type.</exception>
        private object?[] Snapshot(IReadOnlyDictionary<string, object?> row)
        {
            ArgumentNullException.ThrowIfNull(row);
            var values = new object?[columns.Length];
            for (var index = 0; index < values.Length; index++)
            {
                _ = row.TryGetValue(columns[index].Key, out var value);
                values[index] = SnapshotValue(value, columns[index].Value, descriptors is null ? default : descriptors[index]);
            }

            return values;
        }

        /// <summary>Writes the buffered rows as one record batch.</summary>
        /// <param name="encoder">Reusable Zstandard context.</param>
        /// <param name="packed">Reusable compressed body.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask Flush(ZstdSharp.Compressor? encoder, MemoryStream? packed)
        {
            await using var body = new MemoryStream();
            var nodes = new long[_nodeCount * PairWords];
            var node = 0;
            var buffers = new List<long>();
            for (var index = 0; index < columns.Length; index++)
            {
                var values = new object?[_batch.Count];
                for (var row = 0; row < values.Length; row++)
                {
                    values[row] = _batch[row][index];
                }

                AppendNode(index, values, body, buffers, nodes, ref node);
            }

            await WriteRecord(_batch.Count, body, nodes, buffers, encoder, packed);
            _batch.Clear();
        }

        /// <summary>Writes the metadata and body without copying the encoded buffer.</summary>
        /// <param name="count">Rows in this record batch.</param>
        /// <param name="body">Encoded column data.</param>
        /// <param name="nodes">Node metadata.</param>
        /// <param name="buffers">Buffer layout.</param>
        /// <param name="encoder">Optional compression context.</param>
        /// <param name="packed">Reusable compressed buffer.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask WriteRecord(int count, MemoryStream body, long[] nodes, List<long> buffers, ZstdSharp.Compressor? encoder, MemoryStream? packed)
        {
            if (_dictionaries is not null || _nestedDictionaryState.Columns.Count != 0)
            {
                await WriteDictionaries(encoder, packed);
            }

            await WriteBody(count, body, nodes, buffers, encoder, packed, null);
        }

        /// <summary>Counts variable-buffer fields in the message being written.</summary>
        /// <param name="dictionary">Optional dictionary column ordinal.</param>
        /// <returns>Number of view fields in physical order.</returns>
        private int CountViews(long? dictionary)
        {
            if (descriptors is null)
            {
                return 0;
            }

            if (dictionary.HasValue)
            {
                return _nestedDictionaryState.Fields.TryGetValue(dictionary.Value, out var field)
                    ? (field with { DictionaryId = null }).ViewCount
                    : (descriptors[(int)dictionary.Value] with { DictionaryId = null }).ViewCount;
            }

            var count = 0;
            for (var index = 0; index < descriptors.Length; index++)
            {
                if (_dictionaries?[index] is null)
                {
                    count += descriptors[index].ViewCount;
                }
            }

            return count;
        }

        /// <summary>Writes a record or dictionary message and tracks its footer block.</summary>
        /// <param name="count">Value count.</param>
        /// <param name="body">Message body.</param>
        /// <param name="nodes">Field nodes.</param>
        /// <param name="buffers">Buffer descriptors.</param>
        /// <param name="encoder">Optional Zstandard context.</param>
        /// <param name="packed">Reusable compressed body.</param>
        /// <param name="dictionary">Dictionary identifier and delta flag, or null for a record batch.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask WriteBody(
            int count,
            MemoryStream body,
            long[] nodes,
            List<long> buffers,
            ZstdSharp.Compressor? encoder,
            MemoryStream? packed,
            (long Id, bool Delta)? dictionary)
        {
            byte? codec = null;
            if (packed is not null)
            {
                codec = encoder is null ? Lz4Codec : ZstdCodec;
                CompressBuffers(body, buffers, packed, encoder);
                body = packed;
            }

            var frame = RecordFrame(count, nodes, [.. buffers], body.Length, codec, dictionary, CountViews(dictionary?.Id));
            if (_blocks is not null)
            {
                var blocks = dictionary.HasValue ? _dictionaryBlocks ??= [] : _blocks;
                blocks.AddRange([_position, frame.Length, body.Length]);
            }

            await Emit(frame);
            await Emit(body.GetBuffer().AsMemory(0, (int)body.Length));
        }

        /// <summary>Writes the file footer, its length and the trailing magic.</summary>
        /// <param name="schema">Schema table.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask Footer(SortedDictionary<int, object> schema)
        {
            var footer = ArrowFlatWriter.Build(new()
            {
                [FooterVersionField] = VersionV5,
                [FooterSchemaField] = schema,
                [FooterDictionariesField] = new ArrowFlatStructs((_dictionaryBlocks?.Count ?? 0) / (BlockSize / sizeof(long)), _dictionaryBlocks?.ToArray() ?? []),
                [FooterBatchesField] = new ArrowFlatStructs(_blocks!.Count / (BlockSize / sizeof(long)), [.. _blocks]),
            });
            var trailer = new byte[PrefixSize + MagicSize];
            BinaryPrimitives.WriteInt32LittleEndian(trailer, footer.Length);
            FileMagicBytes.AsSpan(0, MagicSize).CopyTo(trailer.AsSpan(PrefixSize));
            await Emit(footer);
            await Emit(trailer);
        }

        /// <summary>Writes bytes and advances the position.</summary>
        /// <param name="bytes">Bytes to write.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask Emit(ReadOnlyMemory<byte> bytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await destination.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            _position += bytes.Length;
        }
    }
}
