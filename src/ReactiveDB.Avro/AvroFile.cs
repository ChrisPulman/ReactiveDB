// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads Apache Avro object container files without generated serializers.</summary>
public static class AvroFile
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

    /// <summary>Variable length integer shift limit.</summary>
    private const int ShiftLimit = 70;

    /// <summary>Variable length integer payload mask.</summary>
    private const int PayloadMask = 127;

    /// <summary>Variable length integer continuation flag.</summary>
    private const int Continuation = 128;

    /// <summary>Branch count of a nullable union.</summary>
    private const int NullableBranches = 2;

    /// <summary>Strict UTF-8 decoder.</summary>
    /// <returns>The decoded or validated result.</returns>
    private static readonly UTF8Encoding Utf8 = new(false, true);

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
        return ReadCoreAsync(source, cancellationToken);
    }

    /// <summary>Streams decoded records from a validated source.</summary>
    /// <param name="source">Readable container stream.</param>
    /// <param name="cancellationToken">Execution cancellation.</param>
    /// <returns>Decoded records.</returns>
    /// <exception cref="InvalidDataException">The container is malformed.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadCoreAsync(
        Stream source,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var magic = new byte[4];
        await source.ReadExactlyAsync(magic, cancellationToken).ConfigureAwait(false);
        if (!magic.AsSpan().SequenceEqual("Obj\u0001"u8))
        {
            throw new InvalidDataException("Invalid Avro object container magic.");
        }

        var metadata = ReadMetadata(source, cancellationToken);
        var codec = Codec(metadata);
        using var schema = Schema(metadata);
        var sync = new byte[SyncBytes];
        await source.ReadExactlyAsync(sync, cancellationToken).ConfigureAwait(false);
        var nextSync = new byte[sync.Length];
        var first = new byte[1];
        while (await source.ReadAsync(first, cancellationToken).ConfigureAwait(false) != 0)
        {
            var count = Long(source, first[0], cancellationToken);
            if (count is <= 0 or > MaximumEntries)
            {
                throw new InvalidDataException("Invalid Avro record block count.");
            }

            var payload = Bytes(source, cancellationToken);
            await source.ReadExactlyAsync(nextSync, cancellationToken).ConfigureAwait(false);
            if (!nextSync.AsSpan().SequenceEqual(sync))
            {
                throw new InvalidDataException("The Avro block sync marker does not match.");
            }

            await using var block = Decode(payload, codec, cancellationToken);

            for (long index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return (IReadOnlyDictionary<string, object?>)Value(block, schema.RootElement, cancellationToken)!;
            }

            if (block.Position != block.Length)
            {
                throw new InvalidDataException("Avro block size and record count disagree.");
            }
        }
    }

    /// <summary>Reads bounded header metadata blocks.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static Dictionary<string, byte[]> ReadMetadata(Stream source, CancellationToken token)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        while (true)
        {
            var count = Long(source, token);
            if (count == 0)
            {
                return result;
            }

            var sized = count < 0;
            count = Count(count);
            total += count;
            if (total > MaximumEntries)
            {
                throw new InvalidDataException("Too many Avro metadata entries.");
            }

            using var block = sized ? new MemoryStream(Bytes(source, token), false) : null;
            var input = block ?? source;
            for (long index = 0; index < count; index++)
            {
                var key = Utf8.GetString(Bytes(input, token));
                if (!result.TryAdd(key, Bytes(input, token)))
                {
                    throw new InvalidDataException("Duplicate Avro metadata key.");
                }
            }

            Complete(block);
        }
    }

    /// <summary>Decodes a bounded data block.</summary>
    /// <param name="payload">Encoded block bytes.</param>
    /// <param name="codec">Validated compression codec.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static MemoryStream Decode(byte[] payload, string codec, CancellationToken token)
    {
        if (codec == "null")
        {
            return new(payload, false);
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
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static object? Value(Stream source, JsonElement schema, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (schema.ValueKind == JsonValueKind.Array)
        {
            var branch = Long(source, token);
            if (branch < 0 || branch >= schema.GetArrayLength())
            {
                throw new InvalidDataException("Invalid Avro union branch.");
            }

            return Value(source, schema[(int)branch], token);
        }

        return Type(schema) switch
        {
            "null" => null,
            "boolean" => Boolean(source),
            "int" => Integer(source, token),
            "long" => Long(source, token),
            "float" => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(Fixed(source, sizeof(float), token))),
            "double" => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(Fixed(source, sizeof(double), token))),
            "bytes" => Bytes(source, token),
            "string" => Utf8.GetString(Bytes(source, token)),
            "record" => Record(source, schema, token),
            "array" => Array(source, schema.GetProperty("items"), token),
            _ => throw new InvalidDataException("Unsupported Avro value type."),
        };
    }

    /// <summary>Reads a record in schema field order.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="schema">Schema describing the datum.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    private static Dictionary<string, object?> Record(Stream source, JsonElement schema, CancellationToken token)
    {
        var record = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in schema.GetProperty("fields").EnumerateArray())
        {
            record.Add(field.GetProperty("name").GetString()!, Value(source, field.GetProperty("type"), token));
        }

        return record;
    }

    /// <summary>Reads positive or size-delimited array blocks.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="items">Array element schema.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static object?[] Array(Stream source, JsonElement items, CancellationToken token)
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

            using var block = sized ? new MemoryStream(Bytes(source, token), false) : null;
            for (long index = 0; index < count; index++)
            {
                result.Add(Value(block ?? source, items, token));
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

    /// <summary>Reads an Avro zigzag variable length integer.</summary>
    /// <param name="source">Encoded input.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Decoded integer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Long(Stream source, CancellationToken token) => Long(source, -1, token);

    /// <summary>Reads an Avro zigzag variable length integer.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="first">Already-read first byte, or a negative sentinel.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    /// <exception cref="EndOfStreamException">The encoded input is truncated.</exception>
    private static long Long(Stream source, int first, CancellationToken token)
    {
        ulong value = 0;
        for (var shift = 0; shift < ShiftLimit; shift += VarintBits)
        {
            token.ThrowIfCancellationRequested();
            var next = shift == 0 && first >= 0 ? first : source.ReadByte();
            if (next < 0)
            {
                throw new EndOfStreamException();
            }

            if (shift == LastShift && next > 1)
            {
                throw new InvalidDataException("Avro variable length integer overflow.");
            }

            value |= (ulong)(next & PayloadMask) << shift;
            if ((next & Continuation) == 0)
            {
                return (long)(value >> 1) ^ -((long)value & 1);
            }
        }

        throw new InvalidDataException("Invalid Avro variable length integer.");
    }

    /// <summary>Reads a length-prefixed byte sequence.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static byte[] Bytes(Stream source, CancellationToken token)
    {
        var size = Long(source, token);
        if (size is < 0 or > MaximumBytes)
        {
            throw new InvalidDataException("Invalid Avro byte sequence length.");
        }

        return Fixed(source, (int)size, token);
    }

    /// <summary>Reads exactly the requested bytes.</summary>
    /// <param name="source">Encoded input stream.</param>
    /// <param name="size">Requested byte count.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The decoded or validated result.</returns>
    /// <exception cref="EndOfStreamException">The encoded input is truncated.</exception>
    private static byte[] Fixed(Stream source, int size, CancellationToken token)
    {
        var bytes = new byte[size];
        var offset = 0;
        while (offset < size)
        {
            token.ThrowIfCancellationRequested();
            var read = source.Read(bytes, offset, size - offset);
            if (read == 0)
            {
                throw new EndOfStreamException();
            }

            offset += read;
        }

        return bytes;
    }

    /// <summary>Gets the simple schema type name.</summary>
    /// <param name="schema">Schema describing the datum.</param>
    /// <returns>The decoded or validated result.</returns>
    private static string? Type(JsonElement schema) => schema.ValueKind == JsonValueKind.String
        ? schema.GetString()
        : schema.GetProperty("type").GetString();

    /// <summary>Rejects unsupported schemas before reading records.</summary>
    /// <param name="schema">Schema describing the datum.</param>
    /// <param name="depth">Current schema nesting depth.</param>
    /// <exception cref="InvalidDataException">The encoded data or schema is invalid or unsupported.</exception>
    private static void Validate(JsonElement schema, int depth)
    {
        if (depth > MaximumDepth)
        {
            throw new InvalidDataException("Avro schema nesting exceeds the limit.");
        }

        if (schema.ValueKind == JsonValueKind.Array)
        {
            ValidateUnion(schema, depth);
            return;
        }

        switch (Type(schema))
        {
            case "record":
            {
                ValidateRecord(schema, depth);
                break;
            }

            case "array":
            {
                Validate(schema.GetProperty("items"), depth + 1);
                break;
            }

            default:
            {
                if (!Primitive(Type(schema)))
                {
                    throw new InvalidDataException("Unsupported Avro schema type or named reference.");
                }

                break;
            }
        }
    }

    /// <summary>Recognizes supported primitive schema names.</summary>
    /// <param name="type">Schema type name.</param>
    /// <returns>Whether the type has a primitive decoder.</returns>
    private static bool Primitive(string? type) => type is "null" or "boolean" or "int" or "long" or "float" or "double" or "bytes" or "string";

    /// <summary>Validates inline record fields.</summary>
    /// <param name="schema">Record schema.</param>
    /// <param name="depth">Current nesting.</param>
    /// <exception cref="InvalidDataException">Field names are duplicated.</exception>
    private static void ValidateRecord(JsonElement schema, int depth)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in schema.GetProperty("fields").EnumerateArray())
        {
            if (!names.Add(field.GetProperty("name").GetString()!))
            {
                throw new InvalidDataException("Duplicate Avro record field.");
            }

            Validate(field.GetProperty("type"), depth + 1);
        }
    }

    /// <summary>Validates a two-branch nullable union.</summary>
    /// <param name="schema">Union schema.</param>
    /// <param name="depth">Current nesting.</param>
    /// <exception cref="InvalidDataException">The union is unsupported.</exception>
    private static void ValidateUnion(JsonElement schema, int depth)
    {
        if (schema.GetArrayLength() != NullableBranches)
        {
            throw new InvalidDataException("Only nullable two-branch Avro unions are supported.");
        }

        var nullable = false;
        foreach (var item in schema.EnumerateArray())
        {
            Validate(item, depth + 1);
            nullable |= Type(item) == "null";
        }

        if (!nullable)
        {
            throw new InvalidDataException("Only nullable two-branch Avro unions are supported.");
        }
    }

    /// <summary>Resolves the supported block codec.</summary>
    /// <param name="metadata">Container metadata.</param>
    /// <returns>Validated codec name.</returns>
    /// <exception cref="InvalidDataException">The codec is unsupported.</exception>
    private static string Codec(Dictionary<string, byte[]> metadata)
    {
        var codec = metadata.TryGetValue("avro.codec", out var bytes) ? Utf8.GetString(bytes) : "null";
        return codec is "null" or "deflate" ? codec : throw new InvalidDataException("Unsupported Avro block codec.");
    }

    /// <summary>Reads and validates the embedded record schema.</summary>
    /// <param name="metadata">Container metadata.</param>
    /// <returns>Owned validated schema document.</returns>
    /// <exception cref="InvalidDataException">The schema is missing or is not a record.</exception>
    private static JsonDocument Schema(Dictionary<string, byte[]> metadata)
    {
        if (!metadata.TryGetValue("avro.schema", out var bytes))
        {
            throw new InvalidDataException("The Avro schema metadata is missing.");
        }

        var schema = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = MaximumDepth });
        try
        {
            Validate(schema.RootElement, 0);
            if (Type(schema.RootElement) != "record")
            {
                throw new InvalidDataException("The root Avro schema must be a record.");
            }

            return schema;
        }
        catch
        {
            schema.Dispose();
            throw;
        }
    }
}
