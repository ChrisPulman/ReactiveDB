// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Avro container encoding and decoding.</summary>
public static partial class AvroFile
{
    /// <summary>Default records per output block.</summary>
    private const int DefaultBlockRecords = 1024;

    /// <summary>Writes an Avro object container with up to 1024 records per block.</summary>
    /// <param name="destination">Writable stream left open after writing.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Rows in schema order by field name.</param>
    /// <returns>Completion of the container writes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream destination, string schema, IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records) =>
        WriteAsync(destination, schema, records, false, DefaultBlockRecords, CancellationToken.None);

    /// <summary>Writes an Avro object container with up to 1024 records per block.</summary>
    /// <param name="destination">Writable stream left open after writing.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Rows in schema order by field name.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Completion of the container writes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream destination, string schema, IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records, CancellationToken cancellationToken) =>
        WriteAsync(destination, schema, records, false, DefaultBlockRecords, cancellationToken);

    /// <summary>Writes an Avro object container with up to 1024 records per block.</summary>
    /// <param name="destination">Writable stream left open after writing.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Rows in schema order by field name.</param>
    /// <param name="deflate">Use raw DEFLATE compression.</param>
    /// <returns>Completion of the container writes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream destination, string schema, IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records, bool deflate) =>
        WriteAsync(destination, schema, records, deflate, DefaultBlockRecords, CancellationToken.None);

    /// <summary>Writes an Avro object container with up to 1024 records per block.</summary>
    /// <param name="destination">Writable stream left open after writing.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Rows in schema order by field name.</param>
    /// <param name="deflate">Use raw DEFLATE compression.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Completion of the container writes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream destination, string schema, IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records, bool deflate, CancellationToken cancellationToken) =>
        WriteAsync(destination, schema, records, deflate, DefaultBlockRecords, cancellationToken);

    /// <summary>Writes an Avro object container with up to 1024 records per block.</summary>
    /// <param name="destination">Writable stream left open after writing.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Rows in schema order by field name.</param>
    /// <param name="codec">Block compression codec.</param>
    /// <returns>Completion of the container writes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The codec is undefined.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    [System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
    public static Task WriteAsync(Stream destination, string schema, IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records, AvroCodec codec) =>
        WriteAsync(destination, schema, records, codec, DefaultBlockRecords, CancellationToken.None);

    /// <summary>Writes an Avro object container with up to 1024 records per block.</summary>
    /// <param name="destination">Writable stream left open after writing.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Rows in schema order by field name.</param>
    /// <param name="codec">Block compression codec.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Completion of the container writes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The codec is undefined.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    [System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
    public static Task WriteAsync(Stream destination, string schema, IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records, AvroCodec codec, CancellationToken cancellationToken) =>
        WriteAsync(destination, schema, records, codec, DefaultBlockRecords, cancellationToken);

    /// <summary>Writes an Avro object container using the supplied record schema. Leaves the stream open.</summary>
    /// <param name="destination">Writable stream. Discard partial output on cancellation or failure.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Asynchronous sequence of field dictionaries.</param>
    /// <param name="deflate">Compress each block using raw DEFLATE.</param>
    /// <param name="recordsPerBlock">Maximum records buffered per block, from one through one million.</param>
    /// <param name="cancellationToken">Cancels enumeration, encoding and destination writes.</param>
    /// <returns>Completion of all container writes.</returns>
    /// <exception cref="ArgumentNullException">A required argument or record is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The block record count is out of range.</exception>
    /// <exception cref="InvalidDataException">An unsupported schema, invalid value or oversized block was supplied.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(
        Stream destination,
        string schema,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records,
        bool deflate,
        int recordsPerBlock,
        CancellationToken cancellationToken) =>
        WriteAsync(destination, schema, records, deflate ? AvroCodec.Deflate : AvroCodec.None, recordsPerBlock, cancellationToken);

    /// <summary>Writes an Avro object container using the supplied record schema. Leaves the stream open.</summary>
    /// <param name="destination">Writable stream. Discard partial output on cancellation or failure.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Asynchronous sequence of field dictionaries.</param>
    /// <param name="codec">Block compression codec.</param>
    /// <param name="recordsPerBlock">Maximum records buffered per block, from one through one million.</param>
    /// <param name="cancellationToken">Cancels enumeration, encoding and destination writes.</param>
    /// <returns>Completion of all container writes.</returns>
    /// <exception cref="ArgumentNullException">A required argument or record is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The codec is undefined or the block record count is out of range.</exception>
    /// <exception cref="InvalidDataException">An unsupported schema, invalid value or oversized block was supplied.</exception>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(
        Stream destination,
        string schema,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records,
        AvroCodec codec,
        int recordsPerBlock,
        CancellationToken cancellationToken) =>
        WriteCoreAsync(destination, schema, records, codec, recordsPerBlock, false, cancellationToken);

    /// <summary>Writes typed logical values under recognized annotations and physical values elsewhere. Leaves the stream open.</summary>
    /// <param name="destination">Writable stream. Discard partial output on cancellation or failure.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Asynchronous sequence of field dictionaries.</param>
    /// <param name="codec">Block compression codec.</param>
    /// <param name="recordsPerBlock">Maximum records buffered per block, from one through one million.</param>
    /// <param name="cancellationToken">Cancels enumeration, encoding and destination writes.</param>
    /// <returns>Completion of all container writes.</returns>
    /// <exception cref="ArgumentNullException">A required argument or record is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The codec is undefined or the block record count is out of range.</exception>
    /// <exception cref="InvalidDataException">An unsupported schema, invalid value or oversized block was supplied.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task WriteLogicalAsync(
        Stream destination,
        string schema,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records,
        AvroCodec codec,
        int recordsPerBlock,
        CancellationToken cancellationToken) =>
        WriteCoreAsync(destination, schema, records, codec, recordsPerBlock, true, cancellationToken);

    /// <summary>Writes an Avro object container using the supplied record schema. Leaves the stream open.</summary>
    /// <param name="destination">Writable stream. Discard partial output on cancellation or failure.</param>
    /// <param name="schema">Avro record schema as JSON.</param>
    /// <param name="records">Asynchronous sequence of field dictionaries.</param>
    /// <param name="codec">Block compression codec.</param>
    /// <param name="recordsPerBlock">Maximum records buffered per block, from one through one million.</param>
    /// <param name="logical">Whether to bind logical types.</param>
    /// <param name="cancellationToken">Cancels enumeration, encoding and destination writes.</param>
    /// <returns>Completion of all container writes.</returns>
    /// <exception cref="ArgumentNullException">A required argument or record is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The codec is undefined or the block record count is out of range.</exception>
    /// <exception cref="InvalidDataException">An unsupported schema, invalid value or oversized block was supplied.</exception>
    private static async Task WriteCoreAsync(
        Stream destination,
        string schema,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records,
        AvroCodec codec,
        int recordsPerBlock,
        bool logical,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(records);
        if (codec is not (AvroCodec.None or AvroCodec.Deflate or AvroCodec.Snappy or AvroCodec.Zstandard))
        {
            throw new ArgumentOutOfRangeException(nameof(codec));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recordsPerBlock);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(recordsPerBlock, MaximumEntries);
        cancellationToken.ThrowIfCancellationRequested();
        CheckSize(Utf8.GetByteCount(schema));
        var bytes = Utf8.GetBytes(schema);
        var document = ParseSchema(bytes, logical);
        var sync = RandomNumberGenerator.GetBytes(SyncBytes);
        await WriteHeaderAsync(destination, bytes, sync, codec, cancellationToken).ConfigureAwait(false);
        await using var block = new BoundedBlock();
        var count = 0;
        await using var cursor = records.GetAsyncEnumerator(cancellationToken);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            var record = cursor.Current;
            ArgumentNullException.ThrowIfNull(record);
            WriteRecord(block, document, record, 1, cancellationToken);
            count++;
            if (count != recordsPerBlock)
            {
                continue;
            }

            await WriteBlockAsync(destination, block, count, sync, codec, cancellationToken).ConfigureAwait(false);
            block.SetLength(0);
            count = 0;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (count != 0)
        {
            await WriteBlockAsync(destination, block, count, sync, codec, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Checks a byte or character count before allocating buffers.</summary>
    /// <param name="size">Requested length.</param>
    /// <exception cref="InvalidDataException">The requested value exceeds the limit.</exception>
    private static void CheckSize(int size)
    {
        if (size > MaximumBytes)
        {
            throw new InvalidDataException("Avro value exceeds the size limit.");
        }
    }

    /// <summary>Encodes a field according to its validated schema.</summary>
    /// <param name="output">Block buffer.</param>
    /// <param name="schema">Field definition.</param>
    /// <param name="value">Field value.</param>
    /// <param name="depth">Current value depth.</param>
    /// <param name="token">Cancellation signal.</param>
    private static void WriteValue(Stream output, Node schema, object? value, int depth, CancellationToken token)
    {
        if (schema.Branches is { } branches)
        {
            WriteUnion(output, branches, value, depth, token);
            return;
        }

        if (schema.NullIndex >= 0)
        {
            if (value is null)
            {
                WriteLong(output, schema.NullIndex);
                return;
            }

            WriteLong(output, 1 - schema.NullIndex);
            schema = schema.Element!;
        }

        if (schema.Conversion is { } conversion)
        {
            value = conversion.Encode(value);
        }

        var type = schema.Kind;
        switch (type)
        {
            case "record" when value is IReadOnlyDictionary<string, object?> record:
            {
                WriteRecord(output, schema, record, Enter(depth), token);
                break;
            }

            case "array" when value is IReadOnlyList<object?> array:
            {
                WriteArray(output, schema, array, Enter(depth), token);
                break;
            }

            case "map" when value is IReadOnlyDictionary<string, object?> map:
            {
                WriteMap(output, schema, map, Enter(depth), token);
                break;
            }

            case "enum" when value is string symbol:
            {
                WriteEnum(output, schema.Symbols, symbol);
                break;
            }

            case "fixed" when value is byte[] data:
            {
                WriteFixed(output, schema.Size, data);
                break;
            }

            default:
            {
                WritePrimitive(output, type, value);
                break;
            }
        }
    }

    /// <summary>Writes an explicitly tagged general union without changing value depth.</summary>
    /// <param name="output">Block buffer.</param>
    /// <param name="branches">Union branch schemas.</param>
    /// <param name="value">Explicitly tagged branch and payload.</param>
    /// <param name="depth">Current value depth.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <exception cref="InvalidDataException">The value lacks a valid branch tag.</exception>
    private static void WriteUnion(Stream output, Node[] branches, object? value, int depth, CancellationToken token)
    {
        if (value is not AvroUnion union || (uint)union.BranchIndex >= (uint)branches.Length)
        {
            throw new InvalidDataException("Avro union requires a valid branch tag.");
        }

        WriteLong(output, union.BranchIndex);
        WriteValue(output, branches[union.BranchIndex], union.Value, depth, token);
    }

    /// <summary>Rejects block growth beyond the reader limit before allocating the backing array.</summary>
    private sealed class BoundedBlock : MemoryStream
    {
        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count)
        {
            CheckLength(count);
            base.Write(buffer, offset, count);
        }

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            CheckLength(buffer.Length);
            var offset = (int)Position;
            SetLength(offset + buffer.Length);
            buffer.CopyTo(GetBuffer().AsSpan(offset));
            Position = Length;
        }

        /// <inheritdoc/>
        public override void WriteByte(byte value)
        {
            CheckLength(1);
            base.WriteByte(value);
        }

        /// <summary>Checks an append against the block limit.</summary>
        /// <param name="count">Number of bytes to append.</param>
        /// <exception cref="InvalidDataException">The block would exceed the size limit.</exception>
        private void CheckLength(int count)
        {
            if (Position + count > MaximumBytes)
            {
                throw new InvalidDataException("Encoded Avro block exceeds the size limit.");
            }
        }
    }
}
