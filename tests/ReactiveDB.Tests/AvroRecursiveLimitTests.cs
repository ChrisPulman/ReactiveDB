// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks the depth limit for recursive Avro records and collections.</summary>
public sealed class AvroRecursiveLimitTests
{
    /// <summary>Maximum number of record and collection levels.</summary>
    private const int Limit = 64;

    /// <summary>Record and array pairs preceding the final array.</summary>
    private const int EnclosingArrays = 31;

    /// <summary>Avro encoding of the integer one.</summary>
    private const byte EncodedOne = 2;

    /// <summary>Varint continuation flag.</summary>
    private const ulong Continuation = 128;

    /// <summary>Varint payload mask.</summary>
    private const ulong PayloadMask = 127;

    /// <summary>Recursive record with a nullable next record.</summary>
    private const string RecordSchema = """{"type":"record","name":"Node","fields":[{"name":"next","type":["null","Node"]}]}""";

    /// <summary>Recursive record with a nullable array of records.</summary>
    private const string ArraySchema = """{"type":"record","name":"Node","fields":[{"name":"next","type":["null",{"type":"array","items":"Node"}]}]}""";

    /// <summary>Reads a recursive record at the limit and rejects one level beyond it.</summary>
    /// <param name="depth">Number of record levels, including the root.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(64)]
    [Arguments(65)]
    public async Task ReadsRecursiveRecordDepth(int depth)
    {
        var payload = new byte[depth];
        Array.Fill(payload, EncodedOne, 0, depth - 1); // Union branch 1, encoded as an Avro long.
        await using var stream = Container(RecordSchema, payload);
        if (depth > Limit)
        {
            await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
            return;
        }

        var row = await AvroFile.ReadAsync(stream).SingleAsync();
        for (var i = 1; i < depth; i++)
        {
            row = (IReadOnlyDictionary<string, object?>)row["next"]!;
        }

        await Assert.That(row["next"]).IsNull();
    }

    /// <summary>Counts arrays as levels while treating the nullable union as transparent.</summary>
    /// <param name="exceedsLimit">Whether the last array contains one more record.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsRecursiveArrayDepth(bool exceedsLimit)
    {
        await using var payload = new MemoryStream();
        for (var i = 0; i < EnclosingArrays; i++)
        {
            payload.WriteByte(EncodedOne); // Select array.
            payload.WriteByte(EncodedOne); // One array item.
        }

        payload.WriteByte(EncodedOne); // Array at depth 64.
        payload.WriteByte(exceedsLimit ? EncodedOne : (byte)0);
        if (exceedsLimit)
        {
            payload.WriteByte(0); // Record at depth 65 selects null.
            payload.WriteByte(0); // End its containing array.
        }

        for (var i = 0; i < EnclosingArrays; i++)
        {
            payload.WriteByte(0); // End each enclosing array block.
        }

        await using var stream = Container(ArraySchema, payload.ToArray());
        if (exceedsLimit)
        {
            await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
        }
        else
        {
            var row = await AvroFile.ReadAsync(stream).SingleAsync();
            for (var i = 0; i < EnclosingArrays; i++)
            {
                var items = (object?[])row["next"]!;
                await Assert.That(items.Length).IsEqualTo(1);
                row = (IReadOnlyDictionary<string, object?>)items[0]!;
            }

            await Assert.That(((object?[])row["next"]!).Length).IsEqualTo(0);
        }
    }

    /// <summary>Writes a recursive chain at the limit and rejects one level beyond it.</summary>
    /// <param name="depth">Number of record levels, including the root.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(64)]
    [Arguments(65)]
    public async Task WritesRecursiveRecordDepth(int depth)
    {
        IReadOnlyDictionary<string, object?> row = new Dictionary<string, object?> { ["next"] = null };
        for (var i = 1; i < depth; i++)
        {
            row = new Dictionary<string, object?> { ["next"] = row };
        }

        await using var stream = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [row];
        if (depth > Limit)
        {
            await Assert.That(async () => await AvroFile.WriteAsync(stream, RecordSchema, rows.ToAsyncEnumerable())).Throws<InvalidDataException>();
        }
        else
        {
            await AvroFile.WriteAsync(stream, RecordSchema, rows.ToAsyncEnumerable());
            await Assert.That(stream.Length).IsGreaterThan(0L);
        }
    }

    /// <summary>Rejects a cyclic record before recursion can exhaust the stack.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsCyclicRecord()
    {
        var row = new Dictionary<string, object?>();
        row["next"] = row;
        IReadOnlyDictionary<string, object?>[] rows = [row];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, RecordSchema, rows.ToAsyncEnumerable())).Throws<InvalidDataException>();
    }

    /// <summary>Writes arrays at the boundary and rejects a record at depth 65.</summary>
    /// <param name="exceedsLimit">Whether the deepest array contains a record.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesRecursiveArrayDepth(bool exceedsLimit)
    {
        IReadOnlyDictionary<string, object?>? child = exceedsLimit ? new Dictionary<string, object?> { ["next"] = null } : null;
        IReadOnlyDictionary<string, object?> row = new Dictionary<string, object?> { ["next"] = child is null ? Array.Empty<object?>() : new object?[] { child } };
        for (var i = 0; i < EnclosingArrays; i++)
        {
            row = new Dictionary<string, object?> { ["next"] = new object?[] { row } };
        }

        IReadOnlyDictionary<string, object?>[] rows = [row];
        await using var stream = new MemoryStream();
        if (exceedsLimit)
        {
            await Assert.That(async () => await AvroFile.WriteAsync(stream, ArraySchema, rows.ToAsyncEnumerable())).Throws<InvalidDataException>();
        }
        else
        {
            await AvroFile.WriteAsync(stream, ArraySchema, rows.ToAsyncEnumerable());
            await Assert.That(stream.Length).IsGreaterThan(0L);
        }
    }

    /// <summary>Builds an uncompressed container independently of the writer.</summary>
    /// <param name="schema">Schema JSON.</param>
    /// <param name="payload">Encoded single record.</param>
    /// <returns>A container positioned at its beginning.</returns>
    private static MemoryStream Container(string schema, byte[] payload)
    {
        var stream = new MemoryStream();
        stream.Write("Obj\u0001"u8);
        WriteLong(stream, 1);
        WriteBytes(stream, "avro.schema"u8);
        WriteBytes(stream, Encoding.UTF8.GetBytes(schema));
        WriteLong(stream, 0);
        var sync = new byte[16];
        stream.Write(sync);
        WriteLong(stream, 1);
        WriteBytes(stream, payload);
        stream.Write(sync);
        stream.Position = 0;
        return stream;
    }

    /// <summary>Writes length-prefixed bytes.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="bytes">Bytes to encode.</param>
    private static void WriteBytes(Stream stream, ReadOnlySpan<byte> bytes)
    {
        WriteLong(stream, bytes.Length);
        stream.Write(bytes);
    }

    /// <summary>Writes an Avro zigzag integer.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="value">Integer to encode.</param>
    private static void WriteLong(Stream stream, long value)
    {
        var encoded = (ulong)((value << 1) ^ (value >> 63));
        while (encoded >= Continuation)
        {
            stream.WriteByte((byte)((encoded & PayloadMask) | Continuation));
            encoded >>= 7;
        }

        stream.WriteByte((byte)encoded);
    }
}
