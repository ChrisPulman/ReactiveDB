// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Bounded rejection of malformed and unsupported Arrow IPC streams.</summary>
public sealed class ArrowIpcValidationTests
{
    /// <summary>Rows in the standard two-row batch.</summary>
    private const long Rows = 2;

    /// <summary>Bytes in one aligned body slot.</summary>
    private const long Slot = 8;

    /// <summary>Type union value for Utf8.</summary>
    private const byte Utf8 = 5;

    /// <summary>Byte width of a binary16 value.</summary>
    private const int HalfWidth = 2;

    /// <summary>Type union value for FloatingPoint.</summary>
    private const byte FloatingPoint = 3;

    /// <summary>Type union value for Bool.</summary>
    private const byte Bool = 6;

    /// <summary>Bit width of the standard integer field.</summary>
    private const int Int32Bits = 32;

    /// <summary>First stored integer value.</summary>
    private const int Seven = 7;

    /// <summary>Metadata version V5 value.</summary>
    private const short VersionV5 = 4;

    /// <summary>Field type table index.</summary>
    private const int TypeField = 3;

    /// <summary>Field children vector index.</summary>
    private const int ChildrenField = 5;

    /// <summary>Record batch variadic counts index.</summary>
    private const int VariadicField = 4;

    /// <summary>Bytes in three 32-bit string offsets.</summary>
    private const int OffsetsBytes = OffsetSize * 3;

    /// <summary>Position of the string value bytes.</summary>
    private const int DataStart = 16;

    /// <summary>Bytes in the string body.</summary>
    private const int StringBody = 24;

    /// <summary>Standard field name.</summary>
    private const string Name = "v";

    /// <summary>Body with validity 0b01 and 32-bit values 7 and 0.</summary>
    private static readonly byte[] IntBody = [1, 0, 0, 0, 0, 0, 0, 0, 7, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>Rejects malformed message framing.</summary>
    /// <param name="hex">Stream bytes.</param>
    /// <param name="fragment">Expected message fragment.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("FFFF", "ended inside")]
    [Arguments("10000000", "continuation marker")]
    [Arguments("FFFFFFFF01", "ended inside")]
    [Arguments("FFFFFFFFF8FFFFFF", "metadata length")]
    [Arguments("FFFFFFFF00000002", "metadata length")]
    [Arguments("FFFFFFFF0C000000", "metadata length")]
    [Arguments("FFFFFFFF0800000000000000", "ended inside")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsFraming(string hex, string fragment) => AssertFailsAsync<FormatException>(Convert.FromHexString(hex), fragment);

    /// <summary>Rejects a body cut short after valid metadata.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsTruncatedBody()
    {
        byte[] bytes = [.. SchemaFrame(IntField(Name, Int32Bits, true)), .. BatchFrame(Batch(Rows, [Rows, 1], [0, Slot, Slot, Slot]), IntBody)];
        await AssertFailsAsync<FormatException>(bytes[..^1], "ended inside");
    }

    /// <summary>Reads metadata version 4 and decodes nulls from a bitmap.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsVersionFour()
    {
        const short v4 = 3;
        byte[] bytes =
        [
            .. Frame(Message(SchemaType, Schema(IntField(Name, Int32Bits, true)), 0, v4), []),
            .. Frame(Message(RecordBatchType, Batch(Rows, [Rows, 1], [0, Slot, Slot, Slot]), IntBody.Length, v4), IntBody),
        ];
        await using var stream = new MemoryStream(bytes);
        var rows = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo((int)Rows);
        await Assert.That(rows[0][Name]).IsEqualTo(Seven);
        await Assert.That(rows[1][Name]).IsNull();
    }

    /// <summary>Rejects metadata versions outside V4 and V5.</summary>
    /// <param name="version">The stored version value.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments((short)2)]
    [Arguments((short)5)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsVersion(short version) =>
        AssertFailsAsync<NotSupportedException>(Frame(Message(SchemaType, Schema(), 0, version), []), "metadata version");

    /// <summary>Rejects out-of-order, unsupported and unknown message headers.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsMessageOrder()
    {
        var schema = SchemaFrame(IntField(Name, Int32Bits, true));
        var batch = BatchFrame(Batch(Rows, [Rows, 1], [0, Slot, Slot, Slot]), IntBody);
        await AssertFailsAsync<FormatException>([.. schema, .. schema], "more than one schema");
        await AssertFailsAsync<FormatException>(batch, "must begin");
        const byte dictionary = 2;
        const byte tensor = 4;
        await AssertFailsAsync<FormatException>([.. schema, .. Frame(Message(dictionary, Schema(), 0), [])], "absent from the schema");
        await AssertFailsAsync<FormatException>(Frame(Message(dictionary, Schema(), 0), []), "must begin");
        await AssertFailsAsync<FormatException>([.. schema, .. Frame(Message(tensor, Schema(), 0), [])], "header type 4");
        await AssertFailsAsync<FormatException>(Frame(Message(0, Schema(), 0), []), "header type 0");
        var headerless = Build(new() { [0] = VersionV5, [1] = SchemaType });
        Array.Resize(ref headerless, (int)Slot * ((headerless.Length / (int)Slot) + 1));
        await AssertFailsAsync<FormatException>(Frame(headerless, []), "no header");
    }

    /// <summary>Rejects body lengths that are negative, oversized or attached to a schema.</summary>
    /// <param name="bodyLength">The declared body length.</param>
    /// <param name="header">The message header type.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(-8L, RecordBatchType)]
    [Arguments(1L << 30, RecordBatchType)]
    [Arguments(8L, SchemaType)]
    public async Task RejectsBodyLength(long bodyLength, byte header)
    {
        var table = header == SchemaType ? Schema() : Batch(0, [], []);
        var prefix = header == SchemaType ? [] : SchemaFrame();
        await AssertFailsAsync<FormatException>([.. prefix, .. Frame(Message(header, table, bodyLength), new byte[Slot])], "body length");
    }

    /// <summary>Rejects unsupported and malformed schemas.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsSchemas()
    {
        var field = IntField(Name, Int32Bits, true);
        await AssertFailsAsync<NotSupportedException>(Frame(Message(SchemaType, new SortedDictionary<int, object> { [0] = (short)1, [1] = new[] { field } }, 0), []), "Big-endian");
        await AssertFailsAsync<NotSupportedException>(SchemaFrame(field, IntField(Name, Int32Bits, false)), "Duplicate");
        const byte unionType = 14;
        await AssertFailsAsync<NotSupportedException>(SchemaFrame(Field(Name, unionType, true)), "type Union");
        const byte unknown = 30;
        await AssertFailsAsync<NotSupportedException>(SchemaFrame(Field(Name, unknown, true)), "type 30");
        var child = Field(Name, Bool, true);
        child[ChildrenField] = new[] { new SortedDictionary<int, object>() };
        await AssertFailsAsync<FormatException>(SchemaFrame(child), "child fields");
        const int tooMany = 65_537;
        var fields = new SortedDictionary<int, object>[tooMany];
        Array.Fill(fields, []);
        await AssertFailsAsync<FormatException>(SchemaFrame(fields), "too many fields");
    }

    /// <summary>Rejects integer types without a supported width.</summary>
    /// <param name="bits">The declared width, or 0 for an absent width.</param>
    /// <param name="hasType">Whether the Int type table is present.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(32, false)]
    [Arguments(0, true)]
    [Arguments(4, true)]
    [Arguments(12, true)]
    [Arguments(128, true)]
    public async Task RejectsIntegerTypes(int bits, bool hasType)
    {
        var field = IntField(Name, bits, true);
        var type = (SortedDictionary<int, object>)field[TypeField];
        if (bits == 0)
        {
            _ = type.Remove(0);
        }

        if (!hasType)
        {
            _ = field.Remove(TypeField);
        }

        await AssertFailsAsync<FormatException>(SchemaFrame(field), "integer type");
    }

    /// <summary>Rejects floating-point types without a HALF, SINGLE or DOUBLE precision.</summary>
    /// <param name="precision">The declared precision.</param>
    /// <param name="hasType">Whether the FloatingPoint type table is present.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments((short)1, false)]
    [Arguments((short)-1, true)]
    [Arguments((short)3, true)]
    public async Task RejectsFloatingPointTypes(short precision, bool hasType)
    {
        var field = FloatField(precision, true);
        if (!hasType)
        {
            _ = field.Remove(TypeField);
        }

        await AssertFailsAsync<FormatException>(SchemaFrame(field), "floating-point precision");
    }

    /// <summary>Reads an absent precision as the FlatBuffers default, HALF.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsDefaultHalfPrecision()
    {
        const ushort one = 0x3C00;
        var field = Field(Name, FloatingPoint, false);
        var body = new byte[Slot];
        BinaryPrimitives.WriteUInt16LittleEndian(body, one);
        byte[] bytes = [.. SchemaFrame(field), .. BatchFrame(Batch(1, [1, 0], [0, 0, 0, Slot]), body)];
        await using var stream = new MemoryStream(bytes);
        var rows = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
        await Assert.That(rows[0][Name]).IsEqualTo(Half.One);
    }

    /// <summary>Rejects a floating-point value buffer shorter than its declared width requires.</summary>
    /// <param name="precision">The declared precision.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments((short)0)]
    [Arguments((short)1)]
    [Arguments((short)2)]
    public async Task RejectsShortFloatingPointBuffer(short precision)
    {
        var width = HalfWidth << precision;
        byte[] bytes = [.. SchemaFrame(FloatField(precision, false)), .. BatchFrame(Batch(Rows, [Rows, 0], [0, 0, 0, width + 1L]), new byte[StringBody])];
        await AssertFailsAsync<FormatException>(bytes, "floating-point buffer");
    }

    /// <summary>Reads a field whose optional name is absent as the empty name.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsUnnamedField()
    {
        var field = IntField(Name, Int32Bits, false);
        _ = field.Remove(0);
        byte[] bytes = [.. SchemaFrame(field), .. BatchFrame(Batch(1, [1, 0], [0, 0, 0, Slot]), new byte[Slot])];
        await using var stream = new MemoryStream(bytes);
        var rows = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
        await Assert.That(rows[0][string.Empty]).IsEqualTo(0);
    }

    /// <summary>Rejects record batch dimensions that disagree with the schema.</summary>
    /// <param name="variant">The malformed dimension.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("negative")]
    [Arguments("rows")]
    [Arguments("nodes")]
    [Arguments("buffers")]
    [Arguments("variadic")]
    public async Task RejectsBatchLayout(string variant)
    {
        const long tooManyRows = 16_777_217;
        var batch = variant switch
        {
            "negative" => Batch(-1, [Rows, 1], [0, Slot, Slot, Slot]),
            "rows" => Batch(tooManyRows, [Rows, 1], [0, Slot, Slot, Slot]),
            "nodes" => Batch(Rows, [], [0, Slot, Slot, Slot]),
            "buffers" => Batch(Rows, [Rows, 1], [0, Slot]),
            _ => Batch(Rows, [Rows, 1], [0, Slot, Slot, Slot]),
        };
        if (variant == "variadic")
        {
            batch[VariadicField] = new long[] { 1, 1 };
        }

        await AssertIntBatchAsync(batch, IntBody, true, "does not match its schema");
    }

    /// <summary>Rejects field nodes inconsistent with the batch or schema.</summary>
    /// <param name="length">The node length.</param>
    /// <param name="nulls">The node null count.</param>
    /// <param name="nullable">Whether the field allows nulls.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(3L, 1L, true)]
    [Arguments(2L, -1L, true)]
    [Arguments(2L, 3L, true)]
    [Arguments(2L, 1L, false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsFieldNodes(long length, long nulls, bool nullable) =>
        AssertIntBatchAsync(Batch(Rows, [length, nulls], [0, Slot, Slot, Slot]), IntBody, nullable, "field node");

    /// <summary>Rejects buffers outside the body or misaligned.</summary>
    /// <param name="offset">The validity buffer offset.</param>
    /// <param name="length">The validity buffer length.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(-8L, 8L)]
    [Arguments(0L, -1L)]
    [Arguments(64L, 0L)]
    [Arguments(8L, 16L)]
    [Arguments(4L, 4L)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsBuffers(long offset, long length) =>
        AssertIntBatchAsync(Batch(Rows, [Rows, 1], [offset, length, Slot, Slot]), IntBody, true, "exceeds its message body");

    /// <summary>Rejects validity bitmaps inconsistent with null counts and value buffers that are too short.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsBitmapsAndValues()
    {
        await AssertIntBatchAsync(Batch(Rows, [Rows, 1], [0, 0, Slot, Slot]), IntBody, true, "without a validity bitmap");
        await AssertIntBatchAsync(Batch(Rows, [Rows, 0], [0, Slot, Slot, Slot]), IntBody, true, "disagrees");
        await AssertIntBatchAsync(Batch(Rows, [Rows, 1], [0, Slot, Slot, OffsetSize]), IntBody, true, "integer buffer");
        const long nine = 9;
        await AssertIntBatchAsync(Batch(nine, [nine, 1], [0, 1, Slot, Slot]), IntBody, true, "too short");
        byte[] booleans = [.. SchemaFrame(Field(Name, Bool, true)), .. BatchFrame(Batch(Rows, [Rows, 0], [0, 0, 0, 0]), [])];
        await AssertFailsAsync<FormatException>(booleans, "Boolean buffer");
    }

    /// <summary>Rejects invalid string offsets and invalid UTF-8.</summary>
    /// <param name="first">The first offset.</param>
    /// <param name="second">The second offset.</param>
    /// <param name="third">The third offset.</param>
    /// <param name="value">The single data byte.</param>
    /// <param name="fragment">Expected message fragment.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(-1, 0, 1, (byte)'a', "string offsets")]
    [Arguments(0, 1, 0, (byte)'a', "string offsets")]
    [Arguments(0, 5, 5, (byte)'a', "string offsets")]
    [Arguments(0, 1, 1, (byte)0xFF, "invalid UTF-8")]
    public async Task RejectsStrings(int first, int second, int third, byte value, string fragment)
    {
        var body = new byte[StringBody];
        BinaryPrimitives.WriteInt32LittleEndian(body, first);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(OffsetSize), second);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(OffsetsBytes - OffsetSize), third);
        body[DataStart] = value;
        byte[] bytes = [.. SchemaFrame(Field(Name, Utf8, true)), .. BatchFrame(Batch(Rows, [Rows, 0], [0, 0, 0, OffsetsBytes, DataStart, 1]), body)];
        await AssertFailsAsync<FormatException>(bytes, fragment);
    }

    /// <summary>Rejects an offsets buffer shorter than the row count requires.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsShortOffsets()
    {
        byte[] bytes = [.. SchemaFrame(Field(Name, Utf8, true)), .. BatchFrame(Batch(Rows, [Rows, 0], [0, 0, 0, Slot, Slot, 0]), new byte[Slot])];
        await AssertFailsAsync<FormatException>(bytes, "offsets buffer");
    }

    /// <summary>Reads a single-field integer batch and expects a failure.</summary>
    /// <param name="batch">The record batch table.</param>
    /// <param name="body">The batch body.</param>
    /// <param name="nullable">Whether the field allows nulls.</param>
    /// <param name="fragment">Expected message fragment.</param>
    /// <returns>The assertion task.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task AssertIntBatchAsync(SortedDictionary<int, object> batch, byte[] body, bool nullable, string fragment) =>
        AssertFailsAsync<FormatException>([.. SchemaFrame(IntField(Name, Int32Bits, nullable)), .. BatchFrame(batch, body)], fragment);

    /// <summary>Creates a floating-point field with an explicit precision.</summary>
    /// <param name="precision">The declared precision.</param>
    /// <param name="nullable">Whether nulls are allowed.</param>
    /// <returns>The field table.</returns>
    private static SortedDictionary<int, object> FloatField(short precision, bool nullable)
    {
        var field = Field(Name, FloatingPoint, nullable);
        ((SortedDictionary<int, object>)field[TypeField])[0] = precision;
        return field;
    }

    /// <summary>Reads a stream and expects a specific failure.</summary>
    /// <typeparam name="TException">The expected exception type.</typeparam>
    /// <param name="bytes">The stream bytes.</param>
    /// <param name="fragment">Expected message fragment.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertFailsAsync<TException>(byte[] bytes, string fragment)
        where TException : Exception
    {
        await using var stream = new MemoryStream(bytes);
        var exception = await Assert.That(() => ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None)).Throws<TException>();
        await Assert.That(exception!.Message).Contains(fragment);
    }
}
