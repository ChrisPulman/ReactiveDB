// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite catalog selection and its rejection paths.</summary>
public sealed class SqliteImportCatalogTests
{
    /// <summary>SQLite fixture page length.</summary>
    private const int PageSize = 512;

    /// <summary>SQLite database header length and first B-tree page offset.</summary>
    private const int HeaderSize = 100;

    /// <summary>Offset of the first page cell count.</summary>
    private const int CountOffset = 103;

    /// <summary>Offset of the first page cell content pointer.</summary>
    private const int ContentOffset = 105;

    /// <summary>Offset of the first page cell pointer array.</summary>
    private const int PointersOffset = 108;

    /// <summary>SQLite table leaf page marker.</summary>
    private const byte LeafPage = 13;

    /// <summary>Record header length for five one-byte serial types.</summary>
    private const byte RecordHeaderLength = 6;

    /// <summary>SQLite serial type for integer zero.</summary>
    private const byte ZeroSerial = 8;

    /// <summary>SQLite serial type for integer one.</summary>
    private const byte OneSerial = 9;

    /// <summary>Bytes occupied by a small payload length and rowid.</summary>
    private const int CellPrefixLength = 2;

    /// <summary>Serial type offset for an object name.</summary>
    private const int NameSerialOffset = 2;

    /// <summary>Serial type offset for an owning table name.</summary>
    private const int OwnerSerialOffset = 3;

    /// <summary>Serial type offset for a root page.</summary>
    private const int RootSerialOffset = 4;

    /// <summary>Serial type offset for a definition.</summary>
    private const int SqlSerialOffset = 5;

    /// <summary>Catalog type identifying a table.</summary>
    private const string TableType = "table";

    /// <summary>Name of the reference fixture table.</summary>
    private const string Sample = "sample";

    /// <summary>Rejects duplicate requests without treating case variants as distinct names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateRequestsAreRejected()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await SqliteImportCatalog.SelectAsync(snapshot, [Sample, "SAMPLE"], CancellationToken.None))
            .Throws<ArgumentException>();
    }

    /// <summary>Unknown requested names cannot be silently ignored, even alongside a known name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownRequestIsRejected()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await SqliteImportCatalog.SelectAsync(snapshot, [Sample, "missing"], CancellationToken.None))
            .Throws<InvalidDataException>();
    }

    /// <summary>Views and internal tables do not count as selectable user tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NoUserTablesIsRejected()
    {
        await using var stream = new MemoryStream(Catalog(("view", "visible", false), (TableType, "sqlite_hidden", true)));
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await SqliteImportCatalog.SelectAsync(snapshot, [], CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Case-insensitive catalog duplicates are rejected even when only one table was requested.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AmbiguousCatalogIsRejected()
    {
        await using var stream = new MemoryStream(Catalog((TableType, Sample, true), (TableType, "SAMPLE", true)));
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await SqliteImportCatalog.SelectAsync(snapshot, [Sample], CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rootless selected tables are rejected, while an unselected rootless table is ignored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RootlessTableIsRejectedOnlyWhenSelected()
    {
        await using var stream = new MemoryStream(Catalog((TableType, "normal", true), (TableType, "virtual", false)));
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var (selected, _) = await SqliteImportCatalog.SelectAsync(snapshot, ["NORMAL"], CancellationToken.None);
        await Assert.That(selected.Length).IsEqualTo(1);
        await Assert.That(selected[0].Name).IsEqualTo("normal");
        await Assert.That(async () => await SqliteImportCatalog.SelectAsync(snapshot, ["virtual"], CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(async () => await SqliteImportCatalog.SelectAsync(snapshot, [], CancellationToken.None)).Throws<NotSupportedException>();
    }

    /// <summary>Unsupported table identifiers are rejected before import.</summary>
    /// <param name="name">Invalid source table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("bad-name")]
    [Arguments("9items")]
    [Arguments("white space")]
    public async Task InvalidIdentifierIsRejected(string name)
    {
        await using var stream = new MemoryStream(Catalog((TableType, name, true)));
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await SqliteImportCatalog.SelectAsync(snapshot, [], CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>A malformed source catalog cannot be selected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MalformedSourceIsRejected()
    {
        var bytes = Catalog((TableType, Sample, true));
        var cell = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(PointersOffset));
        bytes[cell + CellPrefixLength] = 1;
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await SqliteImportCatalog.SelectAsync(snapshot, [], CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Builds small synthetic catalog records in a valid reference snapshot.</summary>
    /// <param name="entries">Catalog type, name, and physical-root indicator.</param>
    /// <returns>A snapshot with a replacement catalog leaf page.</returns>
    internal static byte[] Catalog(params (string Type, string Name, bool HasRoot)[] entries)
    {
        var bytes = SqliteFixtureData.Utf8();
        bytes.AsSpan(HeaderSize, PageSize - HeaderSize).Clear();
        bytes[HeaderSize] = LeafPage;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(CountOffset), (ushort)entries.Length);
        var position = PageSize;
        for (var index = 0; index < entries.Length; index++)
        {
            var (type, name, hasRoot) = entries[index];
            var typeBytes = Encoding.UTF8.GetBytes(type);
            var nameBytes = Encoding.UTF8.GetBytes(name);
            var length = RecordHeaderLength + typeBytes.Length + (nameBytes.Length * CellPrefixLength);
            position -= length + CellPrefixLength;
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(PointersOffset + (index * CellPrefixLength)), (ushort)position);
            bytes[position] = (byte)length;
            bytes[position + 1] = (byte)(index + 1);
            var payload = bytes.AsSpan(position + CellPrefixLength, length);
            payload[0] = RecordHeaderLength;
            payload[1] = (byte)(LeafPage + (CellPrefixLength * typeBytes.Length));
            payload[NameSerialOffset] = (byte)(LeafPage + (CellPrefixLength * nameBytes.Length));
            payload[OwnerSerialOffset] = payload[NameSerialOffset];
            payload[RootSerialOffset] = hasRoot ? OneSerial : ZeroSerial;
            payload[SqlSerialOffset] = 0;
            typeBytes.CopyTo(payload[RecordHeaderLength..]);
            nameBytes.CopyTo(payload[(RecordHeaderLength + typeBytes.Length)..]);
            nameBytes.CopyTo(payload[(RecordHeaderLength + typeBytes.Length + nameBytes.Length)..]);
        }

        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(ContentOffset), (ushort)position);
        return bytes;
    }
}
