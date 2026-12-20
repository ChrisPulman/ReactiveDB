// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Real framed dictionary stream regression fixtures.</summary>
public sealed class ArrowDictionaryStreamTests
{
    /// <summary>Fixture id.</summary>
    private const long Id = 7;

    /// <summary>Fixture dictionary type.</summary>
    private const byte DictionaryType = 2;

    /// <summary>Fixture delta slot.</summary>
    private const int DeltaSlot = 2;

    /// <summary>Fixture dictionary slot.</summary>
    private const int DictionarySlot = 4;

    /// <summary>Fixture bits.</summary>
    private const int Bits = 32;

    /// <summary>Fixture alignment.</summary>
    private const int Alignment = 8;

    /// <summary>Fixture first.</summary>
    private const int First = 11;

    /// <summary>Fixture second.</summary>
    private const int Second = 22;

    /// <summary>Fixture appended.</summary>
    private const int Appended = 33;

    /// <summary>Fixture replacement.</summary>
    private const int Replacement = 44;

    /// <summary>Fixture final row.</summary>
    private const int FinalRow = 3;

    /// <summary>Fixture delta row.</summary>
    private const int DeltaRow = 2;

    /// <summary>Fixture invalid width.</summary>
    private const int InvalidWidth = 24;

    /// <summary>Reads a base, delta, replacement and reordered indices across batch boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsDictionaryLifecycle()
    {
        await using var stream = new MemoryStream([
            .. Schema(),
            .. DictionaryFrame(Id, false, [First, Second]),
            .. Indices([1, 0]),
            .. DictionaryFrame(Id, true, [Appended]),
            .. Indices([DeltaRow]),
            .. DictionaryFrame(Id, false, [Replacement]),
            .. Indices([0]),
        ]);
        var rows = await Read(stream);
        await Assert.That(rows.Length).IsEqualTo(FinalRow + 1);
        await Assert.That(rows[0]["v"]).IsEqualTo(Second);
        await Assert.That(rows[1]["v"]).IsEqualTo(First);
        await Assert.That(rows[DeltaRow]["v"]).IsEqualTo(Appended);
        await Assert.That(rows[FinalRow]["v"]).IsEqualTo(Replacement);
    }

    /// <summary>Rejects negative and out-of-bounds dictionary indices.</summary>
    /// <param name="index">Invalid index.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(1)]
    [Arguments(int.MaxValue)]
    public async Task RejectsInvalidIndices(int index)
    {
        await using var stream = new MemoryStream([.. Schema(), .. DictionaryFrame(Id, false, [First]), .. Indices([index])]);
        var error = await Assert.That(async () => await Read(stream)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("record batch 0");
        await Assert.That(error.Message).Contains("row 0");
    }

    /// <summary>Rejects a record batch whose dictionary was never supplied.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingDictionary()
    {
        await using var stream = new MemoryStream([.. Schema(), .. Indices([0])]);
        await Assert.That(async () => await Read(stream)).Throws<FormatException>();
    }

    /// <summary>Rejects unknown dictionary identifiers and deltas without a base.</summary>
    /// <param name="id">Dictionary identifier.</param>
    /// <param name="delta">Append to the previous dictionary.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(8L, false)]
    [Arguments(Id, true)]
    public async Task RejectsInvalidDictionaryLifecycle(long id, bool delta)
    {
        await using var stream = new MemoryStream([.. Schema(), .. DictionaryFrame(id, delta, [First])]);
        await Assert.That(async () => await Read(stream)).Throws<FormatException>();
    }

    /// <summary>Rejects missing dictionary record batch metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingBatchMetadata()
    {
        var header = new SortedDictionary<int, object> { [0] = Id };
        await using var stream = new MemoryStream([.. Schema(), .. ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryType, header, 0), [])]);
        await Assert.That(async () => await Read(stream)).Throws<FormatException>();
    }

    /// <summary>Rejects dictionary value buffers extending beyond the body.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsDictionaryBufferBounds()
    {
        var batch = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, Alignment, sizeof(int)]);
        var header = new SortedDictionary<int, object> { [0] = Id, [1] = batch };
        await using var stream = new MemoryStream([.. Schema(), .. ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryType, header, 0), [])]);
        await Assert.That(async () => await Read(stream)).Throws<FormatException>();
    }

    /// <summary>Rejects invalid dictionary index widths in schema metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidIndexType()
    {
        await using var stream = new MemoryStream(Schema(InvalidWidth));
        await Assert.That(async () => await Read(stream)).Throws<FormatException>();
    }

    /// <summary>Resolves every valid integer index width and signedness.</summary>
    /// <param name="bits">Index width.</param>
    /// <param name="signed">Whether indices are signed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(8, false)]
    [Arguments(16, true)]
    [Arguments(32, false)]
    [Arguments(64, true)]
    [Arguments(64, false)]
    public async Task IndexWidths(int bits, bool signed)
    {
        var indices = new byte[Alignment];
        indices[0] = 1;
        var frame = ArrowFlatBuilder.BatchFrame(ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, Alignment]), indices);
        await using var stream = new MemoryStream([.. Schema(bits, signed), .. DictionaryFrame(Id, false, [First, Second]), .. frame]);
        var rows = await Read(stream);
        await Assert.That(rows[0]["v"]).IsEqualTo(Second);
    }

    /// <summary>Null indices can precede the first dictionary message.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AllNull()
    {
        var nulls = ArrowFlatBuilder.BatchFrame(ArrowFlatBuilder.Batch(1, [1, 1], [0, 1, Alignment, sizeof(int)]), new byte[Alignment + Alignment]);
        await using var stream = new MemoryStream([.. Schema(), .. nulls, .. DictionaryFrame(Id, false, [First]), .. Indices([0])]);
        var rows = await Read(stream);
        await Assert.That(rows[0]["v"]).IsNull();
        await Assert.That(rows[1]["v"]).IsEqualTo(First);
    }

    /// <summary>Rejects oversized dictionary headers before allocating a value array.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedDelta()
    {
        var header = new SortedDictionary<int, object> { [0] = Id, [1] = ArrowFlatBuilder.Batch(long.MaxValue, [], []), [DeltaSlot] = true };
        var delta = ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryType, header, 0), []);
        await using var stream = new MemoryStream([.. Schema(), .. DictionaryFrame(Id, false, [First]), .. delta]);
        await Assert.That(async () => await Read(stream)).Throws<FormatException>();
    }

    /// <summary>Rejects missing index bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TruncatedIndex()
    {
        var frame = ArrowFlatBuilder.BatchFrame(ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, 0]), []);
        await using var stream = new MemoryStream([.. Schema(), .. DictionaryFrame(Id, false, [First]), .. frame]);
        await Assert.That(async () => await Read(stream)).Throws<FormatException>();
    }

    /// <summary>Repeated binary references yield independent, caller-owned arrays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryOwnership()
    {
        const byte binary = 4;
        var field = ArrowFlatBuilder.Field("v", binary, true);
        field[DictionarySlot] = new SortedDictionary<int, object> { [0] = Id };
        var body = new byte[Alignment + Alignment];
        body[sizeof(int)] = 1;
        body[Alignment] = First;
        var batch = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, Alignment, Alignment, 1]);
        var header = new SortedDictionary<int, object> { [0] = Id, [1] = batch };
        var frame = ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryType, header, body.Length), body);
        await using var stream = new MemoryStream([.. ArrowFlatBuilder.SchemaFrame(field), .. frame, .. Indices([0, 0])]);
        var rows = await Read(stream);
        ((byte[])rows[0]["v"]!)[0] = 0;
        await Assert.That(((byte[])rows[1]["v"]!)[0]).IsEqualTo((byte)First);
    }

    /// <summary>Fields sharing an identifier must agree on the dictionary value type.</summary>
    /// <param name="compatible">Whether the second field is also a signed integer.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task SharedValues(bool compatible)
    {
        var left = ArrowFlatBuilder.IntField("a", Bits, true);
        var right = ArrowFlatBuilder.IntField("b", compatible ? Bits : Bits + Bits, false);
        left[DictionarySlot] = new SortedDictionary<int, object> { [0] = Id };
        right[DictionarySlot] = left[DictionarySlot];
        var plain = ArrowFlatBuilder.IntField("c", Bits, false);
        var schema = ArrowFlatBuilder.SchemaFrame(left, right, plain);
        var batch = ArrowFlatBuilder.Batch(1, [1, 0, 1, 0, 1, 0], [0, 0, 0, Alignment, 0, 0, Alignment, Alignment, 0, 0, Alignment + Alignment, Alignment]);
        var frame = ArrowFlatBuilder.BatchFrame(batch, Integers([0, 0, 1, 0, Second, 0]));
        await using var stream = new MemoryStream([.. schema, .. DictionaryFrame(Id, false, [First, Second]), .. frame]);
        if (!compatible)
        {
            await Assert.That(async () => await Read(stream)).Throws<FormatException>();
            return;
        }

        var rows = await Read(stream);
        await Assert.That(rows[0]["a"]).IsEqualTo(First);
        await Assert.That(rows[0]["b"]).IsEqualTo(Second);
        await Assert.That(rows[0]["c"]).IsEqualTo(Second);
        stream.Position = 0;
        var source = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteFileAsync(source, output, CancellationToken.None);
        output.Position = 0;
        var imported = await ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(imported.Fields[1].DictionaryId).IsNull();
        const int plainColumn = 2;
        await Assert.That(imported.Fields[plainColumn].Nullable).IsFalse();
        await Assert.That(imported.GetValue(0, 1)).IsEqualTo(Second);
    }

    /// <summary>Creates an integer value schema with dictionary indices.</summary>
    /// <param name="indexBits">Index width.</param>
    /// <param name="signed">Index signedness.</param>
    /// <returns>Encoded bytes.</returns>
    private static byte[] Schema(int indexBits = Bits, bool signed = true)
    {
        var field = ArrowFlatBuilder.IntField("v", Bits, true);
        field[DictionarySlot] = new SortedDictionary<int, object> { [0] = Id, [1] = new SortedDictionary<int, object> { [0] = indexBits, [1] = signed } };
        return ArrowFlatBuilder.SchemaFrame(field);
    }

    /// <summary>Creates a dictionary message containing an integer array.</summary>
    /// <param name="id">Dictionary identifier.</param>
    /// <param name="delta">Append to the previous dictionary.</param>
    /// <param name="values">Integer values.</param>
    /// <returns>Encoded bytes.</returns>
    private static byte[] DictionaryFrame(long id, bool delta, int[] values)
    {
        var body = Integers(values);
        var batch = ArrowFlatBuilder.Batch(values.Length, [values.Length, 0], [0, 0, 0, values.Length * sizeof(int)]);
        var header = new SortedDictionary<int, object> { [0] = id, [1] = batch, [DeltaSlot] = delta };
        return ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryType, header, body.Length), body);
    }

    /// <summary>Creates an index record batch.</summary>
    /// <param name="indices">Dictionary indices.</param>
    /// <returns>Encoded bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] Indices(int[] indices) => ArrowFlatBuilder.BatchFrame(
        ArrowFlatBuilder.Batch(indices.Length, [indices.Length, 0], [0, 0, 0, indices.Length * sizeof(int)]),
        Integers(indices));

    /// <summary>Creates padded little-endian integer body bytes.</summary>
    /// <param name="values">Integer values.</param>
    /// <returns>Encoded bytes.</returns>
    private static byte[] Integers(int[] values)
    {
        var bytes = new byte[((values.Length * sizeof(int)) + Alignment - 1) / Alignment * Alignment];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(index * sizeof(int)), values[index]);
        }

        return bytes;
    }

    /// <summary>Enumerates the public stream reader to force validation.</summary>
    /// <param name="stream">Input stream.</param>
    /// <returns>Decoded rows.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> Read(Stream stream)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in ArrowIpc.ReadStreamAsync(stream, CancellationToken.None))
        {
            rows.Add(row);
        }

        return [.. rows];
    }
}
