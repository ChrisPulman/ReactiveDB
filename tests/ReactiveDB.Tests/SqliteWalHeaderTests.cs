// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Validates SQLite WAL header parsing and rejection of malformed headers.</summary>
public sealed class SqliteWalHeaderTests
{
    /// <summary>Page size used for ordinary test headers.</summary>
    private const int TestPageSize = 4096;

    /// <summary>Valid headers preserve their checksum byte order, including the largest page size.</summary>
    /// <param name="pageSize">Database page size.</param>
    /// <param name="bigEndian">Whether the checksum uses big-endian input words.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TestPageSize, false)]
    [Arguments(TestPageSize, true)]
    [Arguments(65_536, false)]
    [Arguments(65_536, true)]
    public async Task ParsesValidHeader(int pageSize, bool bigEndian)
    {
        var header = SqliteWalBuilder.Build(pageSize, bigEndian);
        var parsed = SqliteWalHeader.Parse(header, pageSize);
        await Assert.That(parsed.BigEndian).IsEqualTo(bigEndian);
    }

    /// <summary>Header length must be exactly 32 bytes.</summary>
    /// <param name="length">Supplied header length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(31)]
    [Arguments(33)]
    public async Task RejectsIncorrectLength(int length)
    {
        var header = new byte[length];
        _ = await Assert.That(() => SqliteWalHeader.Parse(header, TestPageSize)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid magic, format version, and a header page size that differs from the database.</summary>
    /// <param name="offset">Byte offset of the invalid field.</param>
    /// <param name="value">Replacement field value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 0U)]
    [Arguments(4, 0U)]
    [Arguments(8, 2048U)]
    public async Task RejectsInvalidField(int offset, uint value)
    {
        var header = SqliteWalBuilder.Build(TestPageSize, false);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(offset), value);
        _ = await Assert.That(() => SqliteWalHeader.Parse(header, TestPageSize)).Throws<InvalidDataException>();
    }

    /// <summary>Expected page size must be a supported power of two.</summary>
    /// <param name="pageSize">Invalid expected page size.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(256)]
    [Arguments(513)]
    [Arguments(131_072)]
    public async Task RejectsInvalidExpectedPageSize(int pageSize)
    {
        var header = SqliteWalBuilder.Build(TestPageSize, false);
        _ = await Assert.That(() => SqliteWalHeader.Parse(header, pageSize)).Throws<InvalidDataException>();
    }

    /// <summary>Either stored checksum word must match the computed value in both byte orders.</summary>
    /// <param name="bigEndian">Whether the checksum uses big-endian input words.</param>
    /// <param name="offset">Byte offset within the checksum.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, 24)]
    [Arguments(false, 28)]
    [Arguments(true, 24)]
    [Arguments(true, 28)]
    public async Task RejectsInvalidChecksum(bool bigEndian, int offset)
    {
        var header = SqliteWalBuilder.Build(TestPageSize, bigEndian);
        header[offset] ^= 1;
        _ = await Assert.That(() => SqliteWalHeader.Parse(header, TestPageSize)).Throws<InvalidDataException>();
    }
}
