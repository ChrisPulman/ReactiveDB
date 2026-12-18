// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Bounds checks for the Arrow FlatBuffers table reader.</summary>
public sealed class ArrowFlatTableTests
{
    /// <summary>Position of the root table's vtable size in a builder buffer.</summary>
    private const int VTableSize = 4;

    /// <summary>Position of the root table's inline size in a builder buffer.</summary>
    private const int TableSize = 6;

    /// <summary>Position of the root table's signed vtable offset in a builder buffer.</summary>
    private const int TableStart = 10;

    /// <summary>Position of the first inline field in a builder buffer.</summary>
    private const int FirstField = 14;

    /// <summary>Byte width of one pair of 64-bit values.</summary>
    private const int PairSize = sizeof(long) * 2;

    /// <summary>Stored 8-bit value.</summary>
    private const byte ByteValue = 7;

    /// <summary>Stored 16-bit value.</summary>
    private const short ShortValue = -2;

    /// <summary>Stored 32-bit value.</summary>
    private const int IntValue = 5;

    /// <summary>Stored 64-bit value.</summary>
    private const long LongValue = 9;

    /// <summary>Index of the 32-bit field.</summary>
    private const int IntField = 2;

    /// <summary>Index of the 64-bit field.</summary>
    private const int LongField = 3;

    /// <summary>Index of the string field.</summary>
    private const int StringField = 4;

    /// <summary>Index of the child table field.</summary>
    private const int TableField = 5;

    /// <summary>Index of the struct vector field.</summary>
    private const int VectorField = 6;

    /// <summary>Struct vector contents.</summary>
    private static readonly long[] Pair = [11, -12];

    /// <summary>Reads present scalar, string, table and vector fields.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsPresentFields()
    {
        var table = ArrowFlatTable.Root(ArrowFlatBuilder.Build(new()
        {
            [0] = ByteValue,
            [1] = ShortValue,
            [IntField] = IntValue,
            [LongField] = LongValue,
            [StringField] = "ok",
            [TableField] = new SortedDictionary<int, object> { [0] = true },
            [VectorField] = Pair,
        }));
        await Assert.That(table.ReadByte(0)).IsEqualTo(ByteValue);
        await Assert.That(table.ReadInt16(1)).IsEqualTo(ShortValue);
        await Assert.That(table.ReadInt32(IntField)).IsEqualTo(IntValue);
        await Assert.That(table.ReadInt64(LongField)).IsEqualTo(LongValue);
        await Assert.That(table.ReadString(StringField)).IsEqualTo("ok");
        await Assert.That(table.ReadTable(TableField)!.Value.ReadBool(0)).IsTrue();
        var (start, count) = table.ReadVector(VectorField, PairSize);
        await Assert.That(count).IsEqualTo(1);
        await Assert.That(table.ReadInlineInt64(start + sizeof(long))).IsEqualTo(Pair[1]);
    }

    /// <summary>Returns defaults for fields absent from or beyond the vtable.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsAbsentFields()
    {
        var table = ArrowFlatTable.Root(ArrowFlatBuilder.Build(new() { [1] = (byte)1 }));
        const int beyond = 9;
        await Assert.That(table.ReadByte(0)).IsEqualTo((byte)0);
        await Assert.That(table.ReadByte(beyond)).IsEqualTo((byte)0);
        await Assert.That(table.ReadInt16(0)).IsEqualTo((short)0);
        await Assert.That(table.ReadInt32(0)).IsEqualTo(0);
        await Assert.That(table.ReadInt64(0)).IsEqualTo(0L);
        await Assert.That(table.ReadTable(0)).IsNull();
        await Assert.That(table.ReadString(0)).IsNull();
        await Assert.That(table.ReadVector(0, 1).Start).IsEqualTo(-1);
    }

    /// <summary>Rejects invalid metadata strings.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsInvalidUtf8() =>
        _ = await Assert.That(static () => ArrowFlatTable.Root(ArrowFlatBuilder.Build(new() { [0] = new byte[] { 0xFF } })).ReadString(0))
            .Throws<FormatException>();

    /// <summary>Rejects root offsets outside the buffer.</summary>
    /// <param name="hex">The metadata bytes.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("FF000000")]
    [Arguments("0000")]
    public async Task RejectsRoot(string hex) =>
        _ = await Assert.That(() => ArrowFlatTable.Root(Convert.FromHexString(hex))).Throws<FormatException>();

    /// <summary>Rejects corrupted vtables, table sizes and table offsets.</summary>
    /// <param name="position">The patched position.</param>
    /// <param name="value">The patched 16-bit or 32-bit value.</param>
    /// <param name="wide">Whether the patch writes 32 bits.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(VTableSize, 2, false)]
    [Arguments(VTableSize, 0xFFFF, false)]
    [Arguments(TableSize, 2, false)]
    [Arguments(TableSize, 4, false)]
    [Arguments(TableStart, int.MaxValue, true)]
    [Arguments(TableStart, -1000, true)]
    public async Task RejectsCorruptTable(int position, int value, bool wide)
    {
        var bytes = ArrowFlatBuilder.Build(new() { [0] = (byte)1 });
        if (wide)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(position), value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(position), (ushort)value);
        }

        _ = await Assert.That(() => ArrowFlatTable.Root(bytes).ReadByte(0)).Throws<FormatException>();
    }

    /// <summary>Rejects vectors whose element count exceeds the buffer.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsOversizedVector()
    {
        var bytes = ArrowFlatBuilder.Build(new() { [0] = Pair });
        var vector = FirstField + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(FirstField));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(vector), int.MaxValue);
        _ = await Assert.That(() => ArrowFlatTable.Root(bytes).ReadVector(0, PairSize)).Throws<FormatException>();
    }
}
