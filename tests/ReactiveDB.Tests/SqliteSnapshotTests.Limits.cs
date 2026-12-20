// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Exercises snapshot limits and failure cleanup with physical format fixtures.</summary>
public sealed partial class SqliteSnapshotTests
{
    /// <summary>One page beyond the tree depth bound.</summary>
    private const int DeepPageCount = 67;

    /// <summary>One value beyond the column bound.</summary>
    private const int ExcessColumns = 32_768;

    /// <summary>Record header varint width for the wide fixture.</summary>
    private const int WideHeaderBytes = 3;

    /// <summary>Interior table page discriminator.</summary>
    private const byte InteriorKind = 5;

    /// <summary>Header offset of an interior page's right child.</summary>
    private const int RightChildField = 8;

    /// <summary>Local payload fraction numerator.</summary>
    private const int LocalFraction = 32;

    /// <summary>Local payload fraction denominator.</summary>
    private const int FractionDivisor = 255;

    /// <summary>Interior page header width.</summary>
    private const int InteriorHeaderBytes = 12;

    /// <summary>Payload maximum adjustment.</summary>
    private const int PayloadAdjustment = 35;

    /// <summary>Payload minimum adjustment.</summary>
    private const int PayloadMinimumAdjustment = 23;

    /// <summary>Payload that exercises non-minimum local storage.</summary>
    private const int AlternatePayloadBytes = 700;

    /// <summary>Text serial base.</summary>
    private const int TextSerialBase = 13;

    /// <summary>Number of data bits per short varint byte.</summary>
    private const int VarintDataBits = 7;

    /// <summary>Exercises both early iterator disposal and stream truncation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EarlyStopAndTruncatedPage()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var reader = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await using (var schema = reader.ReadSchemaAsync(CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await schema.MoveNextAsync()).IsTrue();
        }

        await using (var rows = reader.ReadTableAsync(SampleName, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
        }

        stream.SetLength(DatabaseHeaderBytes);
        await Assert.That(async () => await Collect(reader.ReadSchemaAsync(CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Closes a file when its header cannot be opened.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FailedFileOpenClosesHandle()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sqlite");
        try
        {
            await File.WriteAllBytesAsync(path, [0]);
            await Assert.That(async () => await SqliteSnapshot.OpenAsync(path, CancellationToken.None)).Throws<InvalidDataException>();
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Rejects excessive tree depth before following the next page.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DepthLimit()
    {
        var bytes = PhysicalSnapshot([1], FixturePageBytes);
        Array.Resize(ref bytes, DeepPageCount * FixturePageBytes);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(PageCountField), DeepPageCount);
        for (var page = IndexTwo; page <= DeepPageCount; page++)
        {
            var start = (page - 1) * FixturePageBytes;
            bytes.AsSpan(start, FixturePageBytes).Clear();
            bytes[start] = InteriorKind;
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(start + IndexFour + 1), FixturePageBytes);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(start + RightChildField), (uint)(page + 1));
        }

        await using var stream = new MemoryStream(bytes);
        await using var reader = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(reader.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Rejects duplicate rowids even when separate pointers identify valid records.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RowOrder()
    {
        var bytes = TableRecord([1]);
        bytes[FixturePageBytes + IndexFour] = IndexTwo;
        bytes.AsSpan(SecondPageCellPointer, sizeof(ushort)).CopyTo(bytes.AsSpan(SecondPageCellPointer + sizeof(ushort)));
        await using var stream = new MemoryStream(bytes);
        await using var reader = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(reader.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a record that exceeds the explicit column bound.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ColumnLimit()
    {
        var payload = new byte[ExcessColumns + WideHeaderBytes];
        EncodeVarint((uint)payload.Length).CopyTo(payload, 0);
        await using var stream = new MemoryStream(PhysicalSnapshot(payload, LargestPageBytes));
        await using var reader = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(reader.ReadTableAsync(SampleName, CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Decodes the alternate local payload calculation with one overflow page.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AlternateLocalPayload()
    {
        var payload = new byte[AlternatePayloadBytes];
        Array.Fill(payload, (byte)'a');
        payload[0] = WideHeaderBytes;
        EncodeVarint((uint)(TextSerialBase + ((payload.Length - WideHeaderBytes) * sizeof(short)))).CopyTo(payload, 1);
        await using var stream = new MemoryStream(PhysicalSnapshot(payload, FixturePageBytes));
        await using var reader = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = await Collect(reader.ReadTableAsync(SampleName, CancellationToken.None));
        await Assert.That(rows[0].Values[0]).IsEqualTo(new string('a', AlternatePayloadBytes - WideHeaderBytes));
    }

    /// <summary>Rejects non-text schema SQL after validating the root page.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CatalogSqlType()
    {
        var bytes = PhysicalSnapshot([1], FixturePageBytes);
        byte[] catalog = [IndexSix, FiveCharacterTextSerial, SixCharacterTextSerial, SixCharacterTextSerial, 1, IndexNine, .. "tablesamplesample"u8, IndexTwo];
        WriteFixtureLeaf(bytes, FixturePageBytes, 1, DatabaseHeaderBytes, catalog);
        await using var stream = new MemoryStream(bytes);
        await using var reader = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(reader.ReadSchemaAsync(CancellationToken.None))).Throws<InvalidDataException>();
    }

    /// <summary>Fully traverses public iterators with two independent cancellation sources.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DistinctEnumerationTokens()
    {
        using var method = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var reader = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var schemas = 0;
        await foreach (var entry in reader.ReadSchemaAsync(method.Token).WithCancellation(enumeration.Token))
        {
            schemas += entry.Type == "table" ? 1 : 0;
        }

        await Assert.That(schemas).IsEqualTo(IndexTwo);
        var count = 0;
        await foreach (var row in reader.ReadTableAsync(SampleName, method.Token).WithCancellation(enumeration.Token))
        {
            count += row.Values.Count == IndexSix ? 1 : 0;
        }

        await Assert.That(count).IsEqualTo(ExpectedRowCount);
    }

    /// <summary>Creates a minimal three-page reference layout with a supplied table record.</summary>
    /// <param name="payload">Physical table record.</param>
    /// <param name="pageSize">Page size.</param>
    /// <returns>Complete standalone snapshot bytes.</returns>
    private static byte[] PhysicalSnapshot(byte[] payload, int pageSize)
    {
        var bytes = new byte[pageSize * IndexThree];
        SqliteFixtureData.Utf8().AsSpan(0, DatabaseHeaderBytes).CopyTo(bytes);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(PageSizeField), pageSize == LargestPageBytes ? (ushort)1 : (ushort)pageSize);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(PageCountField), IndexThree);
        byte[] catalog = [IndexSix, FiveCharacterTextSerial, SixCharacterTextSerial, SixCharacterTextSerial, 1, 0, .. "tablesamplesample"u8, IndexTwo];
        WriteFixtureLeaf(bytes, pageSize, 1, DatabaseHeaderBytes, catalog);
        WriteFixtureLeaf(bytes, pageSize, IndexTwo, 0, payload);
        return bytes;
    }

    /// <summary>Encodes a short positive varint for generated records.</summary>
    /// <param name="value">Value to encode.</param>
    /// <returns>Varint bytes.</returns>
    private static byte[] EncodeVarint(uint value)
    {
        var bytes = new List<byte> { (byte)(value & VarintMask) };
        value >>= VarintDataBits;
        while (value != 0)
        {
            bytes.Add((byte)((value & VarintMask) | ContinuationBit));
            value >>= VarintDataBits;
        }

        bytes.Reverse();
        return bytes.ToArray();
    }

    /// <summary>Writes one leaf record and, when necessary, one overflow page.</summary>
    /// <param name="bytes">Snapshot buffer.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="number">Leaf page number.</param>
    /// <param name="header">Header offset inside the page.</param>
    /// <param name="payload">Record payload.</param>
    private static void WriteFixtureLeaf(byte[] bytes, int pageSize, int number, int header, byte[] payload)
    {
        var pageStart = (number - 1) * pageSize;
        bytes[pageStart + header] = LeafPageKind;
        bytes[pageStart + header + IndexFour] = 1;
        var local = payload.Length;
        if (local > pageSize - PayloadAdjustment)
        {
            var minimum = ((pageSize - InteriorHeaderBytes) * LocalFraction / FractionDivisor) - PayloadMinimumAdjustment;
            local = minimum + ((payload.Length - minimum) % (pageSize - sizeof(uint)));
            local = local > pageSize - PayloadAdjustment ? minimum : local;
        }

        var prefix = EncodeVarint((uint)payload.Length);
        var overflow = local < payload.Length;
        var cell = pageSize - local - prefix.Length - 1 - (overflow ? sizeof(uint) : 0);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(pageStart + header + InteriorKind), (ushort)cell);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(pageStart + header + RightChildField), (ushort)cell);
        prefix.CopyTo(bytes, pageStart + cell);
        bytes[pageStart + cell + prefix.Length] = 1;
        payload.AsSpan(0, local).CopyTo(bytes.AsSpan(pageStart + cell + prefix.Length + 1));
        if (!overflow)
        {
            return;
        }

        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(pageStart + cell + prefix.Length + 1 + local), IndexThree);
        payload.AsSpan(local).CopyTo(bytes.AsSpan((pageSize * IndexTwo) + sizeof(uint)));
    }
}
