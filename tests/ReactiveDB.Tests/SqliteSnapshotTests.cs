// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Reads reference SQLite files and rejects malformed snapshot boundaries.</summary>
public sealed partial class SqliteSnapshotTests
{
    /// <summary>Reference table name.</summary>
    private const string SampleName = "sample";

    /// <summary>Reference fixture constant CatalogCellPointer.</summary>
    private const int CatalogCellPointer = 108;

    /// <summary>Reference fixture constant CatalogContentField.</summary>
    private const int CatalogContentField = 105;

    /// <summary>Reference fixture constant ContinuationBit.</summary>
    private const int ContinuationBit = 128;

    /// <summary>Reference fixture constant DatabaseHeaderBytes.</summary>
    private const int DatabaseHeaderBytes = 100;

    /// <summary>Reference fixture constant ExpectedRowCount.</summary>
    private const int ExpectedRowCount = 71;

    /// <summary>Reference fixture constant FirstPageUsableBody.</summary>
    private const int FirstPageUsableBody = 412;

    /// <summary>Reference fixture constant FiveCharacterTextSerial.</summary>
    private const int FiveCharacterTextSerial = 23;

    /// <summary>Reference fixture constant FixturePageBytes.</summary>
    private const int FixturePageBytes = 512;

    /// <summary>Reference fixture constant IndexEight.</summary>
    private const int IndexEight = 8;

    /// <summary>Reference fixture constant IndexFour.</summary>
    private const int IndexFour = 4;

    /// <summary>Reference fixture constant IndexNine.</summary>
    private const int IndexNine = 9;

    /// <summary>Reference fixture constant IndexSix.</summary>
    private const int IndexSix = 6;

    /// <summary>Reference fixture constant IndexThree.</summary>
    private const int IndexThree = 3;

    /// <summary>Reference fixture constant IndexTwo.</summary>
    private const int IndexTwo = 2;

    /// <summary>Reference fixture constant LargestPageBytes.</summary>
    private const int LargestPageBytes = 65_536;

    /// <summary>Reference fixture constant LastRowId.</summary>
    private const long LastRowId = 70L;

    /// <summary>Reference fixture constant LeafPageKind.</summary>
    private const int LeafPageKind = 13;

    /// <summary>Reference fixture constant MaximumLocalPayload.</summary>
    private const int MaximumLocalPayload = 477;

    /// <summary>Reference fixture constant MinimumExpectedPages.</summary>
    private const uint MinimumExpectedPages = 3U;

    /// <summary>Reference fixture constant MinimumLocalPayload.</summary>
    private const int MinimumLocalPayload = 39;

    /// <summary>Reference fixture constant NegativeInt24Value.</summary>
    private const long NegativeInt24Value = -32_769L;

    /// <summary>Reference fixture constant NegativeInt32Value.</summary>
    private const long NegativeInt32Value = -8_388_609L;

    /// <summary>Reference fixture constant NegativeInt48Boundary.</summary>
    private const long NegativeInt48Boundary = -2_147_483_649L;

    /// <summary>Reference fixture constant NegativeInt64Value.</summary>
    private const long NegativeInt64Value = -140_737_488_355_329L;

    /// <summary>Reference fixture constant OverflowBlobBytes.</summary>
    private const int OverflowBlobBytes = 1500;

    /// <summary>Reference fixture constant OverflowDataBytes.</summary>
    private const int OverflowDataBytes = 508;

    /// <summary>Reference fixture constant PageCountField.</summary>
    private const int PageCountField = 28;

    /// <summary>Reference fixture constant PageSizeField.</summary>
    private const int PageSizeField = 16;

    /// <summary>Reference fixture constant PositiveInt48Boundary.</summary>
    private const long PositiveInt48Boundary = 2_147_483_648L;

    /// <summary>Reference fixture constant PositiveInt48Value.</summary>
    private const long PositiveInt48Value = 140_737_488_355_328L;

    /// <summary>Reference fixture constant RealValue.</summary>
    private const double RealValue = 3.25;

    /// <summary>Reference fixture constant SecondPageCellPointer.</summary>
    private const int SecondPageCellPointer = 520;

    /// <summary>Reference fixture constant SecondPageContentField.</summary>
    private const int SecondPageContentField = 517;

    /// <summary>Reference fixture constant SecondPageInteriorPointer.</summary>
    private const int SecondPageInteriorPointer = 524;

    /// <summary>Reference fixture constant SecondPagePayloadBase.</summary>
    private const int SecondPagePayloadBase = 514;

    /// <summary>Reference fixture constant SecondPageRowIdBase.</summary>
    private const int SecondPageRowIdBase = 513;

    /// <summary>Reference fixture constant SixCharacterTextSerial.</summary>
    private const int SixCharacterTextSerial = 25;

    /// <summary>Reference fixture constant VarintMask.</summary>
    private const int VarintMask = 127;

    /// <summary>Checks real reference files, text encodings, table pages, overflow, and storage classes.</summary>
    /// <param name="encoding">Fixture encoding.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(IndexTwo)]
    [Arguments(IndexThree)]
    public async Task ReferenceSnapshot(int encoding)
    {
        await using var stream = new MemoryStream(Fixture(encoding));
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(snapshot.PageSize).IsEqualTo(FixturePageBytes);
        await Assert.That(snapshot.PageCount).IsGreaterThan(MinimumExpectedPages);
        var schema = await Collect(snapshot.ReadSchemaAsync(CancellationToken.None));
        await Assert.That(schema.Count).IsEqualTo(IndexThree);
        await Assert.That(schema[0].Name).IsEqualTo(SampleName);
        var rows = await Collect(snapshot.ReadTableAsync("SAMPLE", CancellationToken.None));
        await Assert.That(rows.Count).IsEqualTo(ExpectedRowCount);
        await Assert.That(rows[0].RowId).IsEqualTo(long.MinValue);
        await Assert.That(rows[0].Values[0]).IsNull();
        await Assert.That(rows[0].Values[1]).IsEqualTo("Grüße 水 😀");
        await Assert.That(rows[0].Values[IndexTwo]).IsEqualTo(NegativeInt64Value);
        await Assert.That(((byte[])rows[0].Values[IndexThree]!).Length).IsEqualTo(OverflowBlobBytes);
        await Assert.That(rows[0].Values[IndexFour]).IsNull();
        await Assert.That(rows[0].Values[5]).IsEqualTo(string.Empty);
        await Assert.That(rows[1].Values[1]).IsEqualTo(RealValue);
        await Assert.That(rows[1].Values[IndexTwo]).IsEqualTo(PositiveInt48Value);
        await Assert.That(Convert.ToHexString((byte[])rows[1].Values[IndexThree]!)).IsEqualTo("00FF");
        await Assert.That(rows[IndexTwo].Values[1]).IsEqualTo(NegativeInt24Value);
        await Assert.That(rows[IndexTwo].Values[IndexTwo]).IsEqualTo(NegativeInt32Value);
        await Assert.That(rows[7].Values[IndexTwo]).IsEqualTo(PositiveInt48Boundary);
        await Assert.That(rows[IndexEight].Values[1]).IsEqualTo(NegativeInt48Boundary);
        await Assert.That(rows[IndexNine].Values[1]).IsEqualTo(0L);
        await Assert.That(rows[IndexNine].Values[IndexTwo]).IsEqualTo(1L);
        await Assert.That(rows[^1].RowId).IsEqualTo(LastRowId);
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync("no_rowid", CancellationToken.None))).Throws<NotSupportedException>();
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync("missing", CancellationToken.None))).Throws<ArgumentException>();
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync(" ", CancellationToken.None))).Throws<ArgumentException>();
    }

    /// <summary>Rejects corrupt header fields.</summary>
    /// <param name="offset">Byte to corrupt.</param>
    /// <param name="value">Replacement byte.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(PageSizeField, 0)]
    [Arguments(20, 255)]
    [Arguments(21, 0)]
    [Arguments(22, 0)]
    [Arguments(FiveCharacterTextSerial, 0)]
    [Arguments(31, 255)]
    [Arguments(59, IndexNine)]
    public async Task InvalidHeader(int offset, int value)
    {
        var bytes = Fixture(1);
        bytes[offset] = (byte)value;
        await using var stream = new MemoryStream(bytes);
        await Assert.That(async () => await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects unsupported format versions.</summary>
    /// <param name="offset">Header offset.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(18)]
    [Arguments(19)]
    [Arguments(47)]
    public async Task UnsupportedHeader(int offset)
    {
        var bytes = Fixture(1);
        bytes[offset] = IndexNine;
        await using var stream = new MemoryStream(bytes);
        await Assert.That(async () => await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects incomplete headers and page lengths.</summary>
    /// <param name="length">Truncated length.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(99)]
    [Arguments(511)]
    public async Task Truncated(int length)
    {
        await using var stream = new MemoryStream(Fixture(1)[..length]);
        await Assert.That(async () => await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid table page types and pointer arrays.</summary>
    /// <param name="offset">Page field offset.</param>
    /// <param name="value">Replacement byte.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(IndexThree, 255)]
    [Arguments(5, 255)]
    [Arguments(12, 0)]
    [Arguments(IndexEight, 255)]
    public async Task InvalidPage(int offset, int value)
    {
        var bytes = Fixture(1);
        bytes[FixturePageBytes + offset] = (byte)value;
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Rejects child cycles rather than traversing indefinitely.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PageCycle()
    {
        var bytes = Fixture(1);
        var pointer = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(SecondPageInteriorPointer));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FixturePageBytes + pointer), IndexTwo);
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Checks cancellation, ownership, disposal, and argument validation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Lifetime()
    {
        await using var stream = new MemoryStream(Fixture(1));
        await Assert.That(async () => await SqliteSnapshot.OpenAsync(stream, true, new(true))).Throws<OperationCanceledException>();
        var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(snapshot.ReadSchemaAsync(new(true)))).Throws<OperationCanceledException>();
        await snapshot.DisposeAsync();
        await snapshot.DisposeAsync();
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(async () => await Collect(snapshot.ReadSchemaAsync(CancellationToken.None))).Throws<ObjectDisposedException>();
        var owned = new MemoryStream(Fixture(1));
        await (await SqliteSnapshot.OpenAsync(owned, false, CancellationToken.None)).DisposeAsync();
        await Assert.That(owned.CanRead).IsFalse();
        await Assert.That(static async () => await SqliteSnapshot.OpenAsync((Stream)null!, false, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await SqliteSnapshot.OpenAsync(" ", CancellationToken.None)).Throws<ArgumentException>();
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.That(async () => await SqliteSnapshot.OpenAsync(closed, false, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Checks file ownership and conservative sidecar rejection.</summary>
    /// <param name="sidecar">Sidecar suffix.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("-wal")]
    [Arguments("-shm")]
    [Arguments("-journal")]
    public async Task FileSnapshot(string sidecar)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sqlite");
        try
        {
            await File.WriteAllBytesAsync(path, Fixture(1));
            await using (var snapshot = await SqliteSnapshot.OpenAsync(path, CancellationToken.None))
            {
                var rows = await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None));
                await Assert.That(rows.Count).IsEqualTo(ExpectedRowCount);
            }

            await File.WriteAllBytesAsync(path + sidecar, [0]);
            await Assert.That(async () => await SqliteSnapshot.OpenAsync(path, CancellationToken.None)).Throws<NotSupportedException>();
        }
        finally
        {
            File.Delete(path + sidecar);
            File.Delete(path);
        }
    }

    /// <summary>Checks the special LargestPageBytes-byte page-size encoding and empty catalog.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LargestPage()
    {
        var bytes = new byte[LargestPageBytes];
        Fixture(1).AsSpan(0, DatabaseHeaderBytes).CopyTo(bytes);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(PageSizeField), 1);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(PageCountField), 1);
        bytes[DatabaseHeaderBytes] = LeafPageKind;
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(snapshot.PageSize).IsEqualTo(LargestPageBytes);
        await Assert.That((await Collect(snapshot.ReadSchemaAsync(CancellationToken.None))).Count).IsEqualTo(0);
    }

    /// <summary>Rejects malformed record headers, serial types, body lengths, and UTF bytes.</summary>
    /// <param name="hex">Record payload bytes.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("00")]
    [Arguments("03")]
    [Arguments("020A")]
    [Arguments("020B")]
    [Arguments("0206")]
    [Arguments("020F80")]
    [Arguments("0200FF")]
    [Arguments("0280")]
    public async Task InvalidRecord(string hex)
    {
        var bytes = TableRecord(Convert.FromHexString(hex));
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Rejects payload sizes above the allocation limit before allocation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PayloadLimit()
    {
        var bytes = TableRecord([1]);
        var pointer = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(SecondPageCellPointer));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(SecondPageCellPointer), (ushort)(pointer - IndexFour));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(SecondPageContentField), (ushort)(pointer - IndexFour));
        bytes[FixturePageBytes + pointer - IndexFour] = 0xff;
        bytes[FixturePageBytes + pointer - IndexThree] = 0xff;
        bytes[FixturePageBytes + pointer - IndexTwo] = 0xff;
        bytes[FixturePageBytes + pointer - 1] = 0xff;
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid overflow pointers and cyclic or overlong chains.</summary>
    /// <param name="mode">Corruption mode.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(IndexTwo)]
    public async Task InvalidOverflow(int mode)
    {
        var bytes = Fixture(1);
        var rootCell = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(SecondPageInteriorPointer));
        var leaf = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(FixturePageBytes + rootCell));
        var leafStart = (leaf - 1) * FixturePageBytes;
        var cell = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(leafStart + IndexEight));
        var cursor = leafStart + cell;
        var size = 0;
        byte b;
        do
        {
            b = bytes[cursor];
            cursor++;
            size = (size << 7) | (b & VarintMask);
        }
        while (b >= ContinuationBit);
        cursor += IndexNine; // The first fixture rowid is long.MinValue (nine-byte varint).
        var local = MinimumLocalPayload + ((size - MinimumLocalPayload) % OverflowDataBytes);
        local = local > MaximumLocalPayload ? MinimumLocalPayload : local;
        var first = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(cursor + local));
        var overflowStart = ((int)first - 1) * FixturePageBytes;
        if (mode == 0)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(overflowStart), first);
        }
        else if (mode == 1)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(cursor + local), 0);
        }
        else
        {
            var last = overflowStart;
            while (BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(last)) is var next && next != 0)
            {
                last = ((int)next - 1) * FixturePageBytes;
            }

            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(last), first);
        }

        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Rejects malformed catalog records and unsupported virtual storage.</summary>
    /// <param name="mode">Catalog corruption mode.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(IndexTwo)]
    public async Task CatalogValidation(int mode)
    {
        byte[] payload = mode switch
        {
            0 => [1],
            1 => [IndexSix, FiveCharacterTextSerial, SixCharacterTextSerial, SixCharacterTextSerial, IndexEight, 0, .. "tablesamplesample"u8.ToArray()],
            _ => [IndexSix, FiveCharacterTextSerial, SixCharacterTextSerial, SixCharacterTextSerial, 1, 0, .. "tablesamplesample"u8.ToArray(), VarintMask],
        };
        var bytes = Fixture(1);
        bytes.AsSpan(DatabaseHeaderBytes, FirstPageUsableBody).Clear();
        bytes[DatabaseHeaderBytes] = LeafPageKind;
        bytes[104] = 1;
        var position = FixturePageBytes - payload.Length - IndexTwo;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(CatalogContentField), (ushort)position);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(CatalogCellPointer), (ushort)position);
        bytes[position] = (byte)payload.Length;
        bytes[position + 1] = 1;
        payload.CopyTo(bytes, position + IndexTwo);
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        if (mode == 1)
        {
            await Assert.That(async () => await Collect(snapshot.ReadTableAsync(SampleName, CancellationToken.None))).Throws<NotSupportedException>();
        }
        else
        {
            await Assert.That(async () => await Collect(snapshot.ReadSchemaAsync(CancellationToken.None))).Throws<InvalidDataException>();
        }
    }

    /// <summary>Replaces the sample table with one physical record.</summary>
    /// <param name="payload">Physical record bytes.</param>
    /// <returns>Snapshot with replaced table storage.</returns>
    private static byte[] TableRecord(byte[] payload)
    {
        var bytes = Fixture(1);
        bytes.AsSpan(FixturePageBytes, FixturePageBytes).Clear();
        bytes[FixturePageBytes] = LeafPageKind;
        bytes[516] = 1;
        var position = FixturePageBytes - payload.Length - IndexTwo;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(SecondPageContentField), (ushort)position);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(SecondPageCellPointer), (ushort)position);
        bytes[FixturePageBytes + position] = (byte)payload.Length;
        bytes[SecondPageRowIdBase + position] = 1;
        payload.CopyTo(bytes, SecondPagePayloadBase + position);
        return bytes;
    }

    /// <summary>Selects a reference fixture.</summary>
    /// <param name="encoding">Fixture text encoding identifier.</param>
    /// <returns>Selected reference snapshot.</returns>
    private static byte[] Fixture(int encoding) => encoding switch
    {
        IndexTwo => SqliteFixtureData.Utf16Le(),
        IndexThree => SqliteFixtureData.Utf16Be(),
        _ => SqliteFixtureData.Utf8(),
    };

    /// <summary>Materializes an async stream for assertions.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="source">Source enumeration.</param>
    /// <returns>Collected elements.</returns>
    private static async Task<List<T>> Collect<T>(IAsyncEnumerable<T> source)
    {
        var result = new List<T>();
        await foreach (var item in source)
        {
            result.Add(item);
        }

        return result;
    }
}
