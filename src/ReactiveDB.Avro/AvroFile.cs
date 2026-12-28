// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Collections.Frozen;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files without generated serializers.</summary>
public static partial class AvroFile
{
    /// <summary>Maximum encoded or decoded block size.</summary>
    private const int MaximumBytes = 64 * 1024 * 1024;

    /// <summary>Maximum entries in a collection or records in a block.</summary>
    private const int MaximumEntries = 1_000_000;

    /// <summary>Maximum nesting of schema and record values.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Object container synchronization marker length.</summary>
    private const int SyncBytes = 16;

    /// <summary>Scratch buffer capacity for decompression.</summary>
    private const int DecodeBufferBytes = 8192;

    /// <summary>Payload bits per variable length integer byte.</summary>
    private const int VarintBits = 7;

    /// <summary>Last possible variable length integer shift.</summary>
    private const int LastShift = 63;

    /// <summary>Variable length integer payload mask.</summary>
    private const int PayloadMask = 127;

    /// <summary>Variable length integer continuation flag.</summary>
    private const int Continuation = 128;

    /// <summary>Branch count of a nullable union.</summary>
    private const int NullableBranches = 2;

    /// <summary>Strict UTF-8 decoder.</summary>
    /// <returns>The decoded or validated result.</returns>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Shared registry for validating and decoding supported schema types.</summary>
    private static readonly FrozenDictionary<string, Func<Stream, CancellationToken, object?>> Decoders =
        new Dictionary<string, Func<Stream, CancellationToken, object?>>(StringComparer.Ordinal)
        {
            ["null"] = static (_, _) => null,
            ["boolean"] = static (source, _) => Boolean(source),
            ["int"] = static (source, token) => Integer(source, token),
            ["long"] = static (source, token) => Long(source, token),
            ["float"] = static (source, token) => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(Fixed(source, sizeof(float), token))),
            ["double"] = static (source, token) => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(Fixed(source, sizeof(double), token))),
            ["bytes"] = Bytes,
            ["string"] = static (source, token) => ReadText(Bytes(source, token)),
        }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Streams records from an Avro object container.</summary>
    /// <param name="source">Readable stream, left open after enumeration.</param>
    /// <returns>Decoded records.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Stream source) => ReadAsync(source, CancellationToken.None);

    /// <summary>Streams records from an Avro object container, buffering one bounded block.</summary>
    /// <param name="source">Readable stream, left open after enumeration.</param>
    /// <param name="cancellationToken">Cancels reading and record decoding.</param>
    /// <returns>Records containing CLR primitive values, dictionaries and object arrays.</returns>
    /// <exception cref="InvalidDataException">The container or schema is invalid or unsupported.</exception>
    /// <exception cref="EndOfStreamException">The container is truncated.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Stream source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ReadCoreAsync(source, false, null, false, cancellationToken);
    }

    /// <summary>Reads records with recognized Avro logical types converted to their .NET representations.</summary>
    /// <param name="source">Readable container left open by the reader.</param>
    /// <param name="cancellationToken">Execution cancellation.</param>
    /// <returns>Logical values for recognized annotations and physical values otherwise.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadLogicalAsync(Stream source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ReadCoreAsync(source, true, null, false, cancellationToken);
    }

    /// <summary>Streams decoded records from a validated source.</summary>
    /// <param name="source">Readable container stream.</param>
    /// <param name="logical">Whether to bind logical type annotations.</param>
    /// <param name="readerSchema">Optional reader schema.</param>
    /// <param name="sql">Whether to replace Avro value types with SQL values.</param>
    /// <param name="cancellationToken">Execution cancellation.</param>
    /// <returns>Decoded records.</returns>
    /// <exception cref="InvalidDataException">The container is malformed.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadCoreAsync(
        Stream source,
        bool logical,
        string? readerSchema,
        bool sql,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var magic = new byte[4];
        await source.ReadExactlyAsync(magic, cancellationToken).ConfigureAwait(false);
        if (!magic.AsSpan().SequenceEqual("Obj\u0001"u8))
        {
            throw new InvalidDataException("Invalid Avro object container magic.");
        }

        var first = new byte[1];
        var metadata = await ReadMetadataAsync(source, first, cancellationToken).ConfigureAwait(false);
        var codec = Codec(metadata);
        var schema = Schema(metadata, logical && readerSchema is null);
        if (readerSchema is not null)
        {
            schema = ResolveSchema(schema, readerSchema, logical);
        }

        var sync = new byte[SyncBytes];
        await source.ReadExactlyAsync(sync, cancellationToken).ConfigureAwait(false);
        var nextSync = new byte[sync.Length];
        while (await source.ReadAsync(first, cancellationToken).ConfigureAwait(false) != 0)
        {
            var count = await ReadLongAsync(source, first, first[0], cancellationToken).ConfigureAwait(false);
            if (count is <= 0 or > MaximumEntries)
            {
                throw new InvalidDataException("Invalid Avro record block count.");
            }

            var payload = await ReadBytesAsync(source, first, cancellationToken).ConfigureAwait(false);
            await source.ReadExactlyAsync(nextSync, cancellationToken).ConfigureAwait(false);
            if (!nextSync.AsSpan().SequenceEqual(sync))
            {
                throw new InvalidDataException("The Avro block sync marker does not match.");
            }

            await using var block = Decode(payload, codec, cancellationToken);

            for (long index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return RootRecord(block, schema, sql, cancellationToken);
            }

            if (block.Position != block.Length)
            {
                throw new InvalidDataException("Avro block size and record count disagree.");
            }
        }
    }

    /// <summary>Decodes one top-level record.</summary>
    /// <param name="source">Decoded block.</param>
    /// <param name="schema">Record schema.</param>
    /// <param name="sql">Whether to replace Avro value types with SQL values.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The record.</returns>
    private static IReadOnlyDictionary<string, object?> RootRecord(Stream source, Node schema, bool sql, CancellationToken token)
    {
        var record = Value(source, schema, 0, token)!;
        return (IReadOnlyDictionary<string, object?>)(sql ? SqlValue(schema, record)! : record);
    }

    /// <summary>Reads bounded header metadata blocks.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="scratch">Framing byte buffer.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static async ValueTask<Dictionary<string, byte[]>> ReadMetadataAsync(Stream source, byte[] scratch, CancellationToken token)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        var count = await ReadLongAsync(source, scratch, -1, token).ConfigureAwait(false);
        while (count != 0)
        {
            var sized = count < 0;
            count = Count(count);
            total += count;
            if (total > MaximumEntries)
            {
                throw new InvalidDataException("Too many Avro metadata entries.");
            }

            await using var block = sized ? new MemoryStream(await ReadBytesAsync(source, scratch, token).ConfigureAwait(false), false) : null;
            var input = block ?? source;
            for (long index = 0; index < count; index++)
            {
                var key = ReadText(await ReadBytesAsync(input, scratch, token).ConfigureAwait(false));
                if (!result.TryAdd(key, await ReadBytesAsync(input, scratch, token).ConfigureAwait(false)))
                {
                    throw new InvalidDataException("Duplicate Avro metadata key.");
                }
            }

            Complete(block);
            count = await ReadLongAsync(source, scratch, -1, token).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Decodes a bounded data block.</summary>
    /// <param name="payload">Encoded block bytes.</param>
    /// <param name="codec">Validated compression codec.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static MemoryStream Decode(byte[] payload, AvroCodec codec, CancellationToken token)
    {
        if (codec == AvroCodec.None)
        {
            return ReadBlock(payload);
        }

        token.ThrowIfCancellationRequested();
        if (codec == AvroCodec.Snappy)
        {
            return DecodeSnappy(payload, token);
        }

        if (codec == AvroCodec.Zstandard)
        {
            return DecodeZstandard(payload, token);
        }

        using var encoded = new MemoryStream(payload, false);
        using var deflate = new DeflateStream(encoded, CompressionMode.Decompress);
        var decoded = new MemoryStream();
        try
        {
            var buffer = new byte[DecodeBufferBytes];
            int read;
            while ((read = deflate.Read(buffer)) != 0)
            {
                token.ThrowIfCancellationRequested();
                if (decoded.Length + read > MaximumBytes)
                {
                    throw new InvalidDataException("Decoded Avro block exceeds the size limit.");
                }

                decoded.Write(buffer, 0, read);
            }

            decoded.Position = 0;
            return decoded;
        }
        catch
        {
            decoded.Dispose();
            throw;
        }
    }

    /// <summary>Reads one schema-directed datum.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="schema">Schema describing the datum.</param>
    /// <param name="depth">Current value depth.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static object? Value(Stream source, Node schema, int depth, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (schema.Resolve is { } resolve)
        {
            return resolve(source, depth, token);
        }

        if (schema.Branches is { } branches)
        {
            return UnionValue(source, branches, depth, token);
        }

        if (schema.NullIndex >= 0)
        {
            var branch = Long(source, token);
            if (branch is < 0 or >= NullableBranches)
            {
                throw new InvalidDataException("Invalid Avro union branch.");
            }

            if (branch == schema.NullIndex)
            {
                return null;
            }

            schema = schema.Element!;
        }

        return schema.Conversion is { } conversion
            ? conversion.Decode(source, token)
            : schema.Kind switch
            {
                "record" => Record(source, schema, Enter(depth), token),
                "array" => Array(source, schema.Element!, Enter(depth), token),
                "map" => Map(source, schema, Enter(depth), token),
                "enum" => EnumSymbol(source, schema.Symbols, token),
                "fixed" => Fixed(source, schema.Size, token),
                _ => schema.Reader!(source, token),
            };
    }

    /// <summary>Reads a tagged general union without erasing the selected branch.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="branches">Ordered union branch schemas.</param>
    /// <param name="depth">Current value depth.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The selected branch and its decoded value.</returns>
    /// <exception cref="InvalidDataException">The encoded branch is outside the union.</exception>
    private static AvroUnion UnionValue(Stream source, Node[] branches, int depth, CancellationToken token)
    {
        var branch = Long(source, token);
        if (branch < 0 || branch >= branches.Length)
        {
            throw new InvalidDataException("Invalid Avro union branch.");
        }

        var index = (int)branch;
        return new(index, Value(source, branches[index], depth, token));
    }

    /// <summary>Reads a record in schema field order.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="schema">Schema describing the datum.</param>
    /// <param name="depth">Current value depth.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    private static Dictionary<string, object?> Record(Stream source, Node schema, int depth, CancellationToken token)
    {
        ChargeAllocation(source, RecordAllocationBytes * (1L + schema.Fields.Length));
        var record = new Dictionary<string, object?>(schema.Fields.Length, StringComparer.Ordinal);
        foreach (var (name, type) in schema.Fields)
        {
            record.Add(name, Value(source, type, depth, token));
        }

        return record;
    }

    /// <summary>Reads positive or size-delimited array blocks.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="items">Array element schema.</param>
    /// <param name="depth">Current value depth.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static object?[] Array(Stream source, Node items, int depth, CancellationToken token)
    {
        var result = new List<object?>();
        while (true)
        {
            var count = Long(source, token);
            if (count == 0)
            {
                return result.ToArray();
            }

            var sized = count < 0;
            count = Count(count);
            if (result.Count + count > MaximumEntries)
            {
                throw new InvalidDataException("Avro array exceeds the entry limit.");
            }

            ChargeAllocation(source, count * ArrayAllocationBytes);
            using var block = sized ? ReadCollectionBlock(source, token) : null;
            for (long index = 0; index < count; index++)
            {
                result.Add(Value(block ?? source, items, depth, token));
            }

            Complete(block);
        }
    }

    /// <summary>Validates a sized collection block has no trailing bytes.</summary>
    /// <param name="block">Optional size-delimited collection block.</param>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static void Complete(MemoryStream? block)
    {
        if (block is not null && block.Position != block.Length)
        {
            throw new InvalidDataException("Avro collection block size does not match its contents.");
        }
    }

    /// <summary>Checks an absolute collection count without overflowing.</summary>
    /// <param name="count">Signed collection entry count.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static long Count(long count) => count is < -MaximumEntries or > MaximumEntries
        ? throw new InvalidDataException("Invalid Avro collection count.")
        : Math.Abs(count);

    /// <summary>Reads a strictly encoded boolean.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    /// <exception cref="EndOfStreamException">The encoded input is truncated.</exception>
    private static bool Boolean(Stream source) => source.ReadByte() switch
    {
        0 => false,
        1 => true,
        -1 => throw new EndOfStreamException(),
        _ => throw new InvalidDataException("Invalid Avro boolean."),
    };

    /// <summary>Reads a range-checked integer.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static int Integer(Stream source, CancellationToken token)
    {
        var value = Long(source, token);
        return value is < int.MinValue or > int.MaxValue ? throw new InvalidDataException("Avro int overflow.") : (int)value;
    }

    /// <summary>Reads a signed integer from a decoded in-memory block.</summary>
    /// <param name="source">Decoded block.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>The signed integer.</returns>
    /// <exception cref="EndOfStreamException">The block ends inside an integer.</exception>
    private static long Long(Stream source, CancellationToken token)
    {
        ulong value = 0;
        var shift = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var next = source.ReadByte();
            if (next < 0)
            {
                throw new EndOfStreamException();
            }

            if (Accumulate(ref value, next, shift))
            {
                return Unzigzag(value);
            }

            shift += VarintBits;
        }
    }

    /// <summary>Reads a signed integer without synchronous I/O on caller-owned streams.</summary>
    /// <param name="source">Container stream.</param>
    /// <param name="scratch">Single-byte buffer reused for all framing values.</param>
    /// <param name="first">Already consumed first byte or negative sentinel.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>The signed integer.</returns>
    private static async ValueTask<long> ReadLongAsync(Stream source, byte[] scratch, int first, CancellationToken token)
    {
        ulong value = 0;
        var shift = 0;
        while (true)
        {
            if (first < 0)
            {
                await source.ReadExactlyAsync(scratch.AsMemory(0, 1), token).ConfigureAwait(false);
                first = scratch[0];
            }

            if (Accumulate(ref value, first, shift))
            {
                return Unzigzag(value);
            }

            shift += VarintBits;
            first = -1;
        }
    }

    /// <summary>Appends one checked group of seven bits.</summary>
    /// <param name="value">Accumulated unsigned integer.</param>
    /// <param name="next">Encoded byte.</param>
    /// <param name="shift">Current bit offset.</param>
    /// <returns>Whether the integer is complete.</returns>
    /// <exception cref="InvalidDataException">The value exceeds 64 bits.</exception>
    private static bool Accumulate(ref ulong value, int next, int shift)
    {
        if (shift == LastShift && next > 1)
        {
            throw new InvalidDataException("Avro variable length integer overflow.");
        }

        value |= (ulong)(next & PayloadMask) << shift;
        return (next & Continuation) == 0;
    }

    /// <summary>Restores the sign bit from zigzag encoding.</summary>
    /// <param name="value">Encoded value.</param>
    /// <returns>Signed result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Unzigzag(ulong value) => (long)(value >> 1) ^ -((long)value & 1);

    /// <summary>Reads length-prefixed container bytes asynchronously.</summary>
    /// <param name="source">Container stream.</param>
    /// <param name="scratch">Single-byte buffer.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>The payload.</returns>
    /// <exception cref="InvalidDataException">The declared payload exceeds the available bytes.</exception>
    private static async ValueTask<byte[]> ReadBytesAsync(Stream source, byte[] scratch, CancellationToken token)
    {
        var size = await ReadLongAsync(source, scratch, -1, token).ConfigureAwait(false);
        var remaining = ByteCount(size);
        await using var payload = new MemoryStream();
        var buffer = new byte[Math.Min(remaining, DecodeBufferBytes)];
        while (remaining > 0)
        {
            var read = await source.ReadAsync(buffer.AsMemory(0, Math.Min(remaining, buffer.Length)), token).ConfigureAwait(false);
            if (read == 0)
            {
                throw new InvalidDataException("Avro payload length exceeds the available input.");
            }

            await payload.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            remaining -= read;
        }

        return payload.ToArray();
    }

    /// <summary>Reads a length-prefixed byte sequence.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte[] Bytes(Stream source, CancellationToken token)
    {
        var length = ByteCount(Long(source, token));
        return length > source.Length - source.Position
            ? throw new InvalidDataException("Avro byte sequence exceeds the remaining block.")
            : Fixed(source, length, token);
    }

    /// <summary>Checks the declared byte count before allocation.</summary>
    /// <param name="size">Encoded count.</param>
    /// <returns>Bounded array length.</returns>
    /// <exception cref="InvalidDataException">The size is outside the supported range.</exception>
    private static int ByteCount(long size)
    {
        if (size is < 0 or > MaximumBytes)
        {
            throw new InvalidDataException("Invalid Avro byte sequence length.");
        }

        return (int)size;
    }

    /// <summary>Reads exactly the requested bytes.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="size">Requested byte count.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="EndOfStreamException">The encoded input is truncated.</exception>
    private static byte[] Fixed(Stream source, int size, CancellationToken token)
    {
        if (size > source.Length - source.Position)
        {
            throw new EndOfStreamException();
        }

        token.ThrowIfCancellationRequested();
        var bytes = new byte[size];
        source.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Resolves the supported block codec.</summary>
    /// <param name="metadata">Container metadata.</param>
    /// <returns>Validated block codec.</returns>
    /// <exception cref="InvalidDataException">The codec is unsupported.</exception>
    private static AvroCodec Codec(Dictionary<string, byte[]> metadata)
    {
        var codec = metadata.TryGetValue("avro.codec", out var bytes) ? ReadText(bytes) : "null";
        return codec switch
        {
            "null" => AvroCodec.None,
            "deflate" => AvroCodec.Deflate,
            "snappy" => AvroCodec.Snappy,
            "zstandard" => AvroCodec.Zstandard,
            _ => throw new InvalidDataException("Unsupported Avro block codec."),
        };
    }

    /// <summary>Reads and validates the embedded record schema.</summary>
    /// <param name="metadata">Container metadata.</param>
    /// <param name="logical">Whether to bind logical types.</param>
    /// <returns>Owned validated schema document.</returns>
    /// <exception cref="InvalidDataException">The schema is missing or is not a record.</exception>
    private static Node Schema(Dictionary<string, byte[]> metadata, bool logical)
    {
        if (!metadata.TryGetValue("avro.schema", out var bytes))
        {
            throw new InvalidDataException("The Avro schema metadata is missing.");
        }

        return ParseSchema(bytes, logical);
    }

    /// <summary>Validates the common reader and writer schema before processing records.</summary>
    /// <param name="bytes">Encoded JSON schema.</param>
    /// <param name="logical">Whether to bind logical types.</param>
    /// <returns>The validated schema.</returns>
    /// <exception cref="InvalidDataException">The root type is unsupported or the schema is not valid Unicode.</exception>
    private static Node ParseSchema(byte[] bytes, bool logical)
    {
        CheckSize(bytes.Length);
        using var schema = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = MaximumDepth });
        Node root;
        try
        {
            root = new Binder(logical).Bind(schema.RootElement, string.Empty);
        }
        catch (InvalidOperationException error)
        {
            throw new InvalidDataException("The Avro schema contains text that is not valid Unicode.", error);
        }

        return root.Kind == "record" ? root : throw new InvalidDataException("The root Avro schema must be a record.");
    }
}
