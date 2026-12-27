// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Validates authenticated page declarations against stored framing.</summary>
public sealed class ParquetEncryptedPageValidationTests
{
    /// <summary>Data page with one raw byte and a complete encrypted body frame.</summary>
    private const string ValidHeader = "15001502154200";

    /// <summary>Number of data pages representable by signed short ordinals.</summary>
    private const int PageCount = short.MaxValue + 1;

    /// <summary>Public fixture credential.</summary>
    private static readonly byte[] Key = new byte[16];

    /// <summary>Accepts matching header and body framing.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AcceptsMatchingPage()
    {
        var column = Column();
        var reader = new ParquetEncryptedPages(column, false);
        var data = Frame(column, ValidHeader, false, 0);
        var offset = 0;
        var page = reader.Read(data, ref offset);
        await Assert.That(page.RawSize).IsEqualTo(1);
        await Assert.That(page.Body[0]).IsEqualTo((byte)1);
        await Assert.That(offset).IsEqualTo(data.Length);
    }

    /// <summary>Rejects header types, sizes, dictionary identity and checksum declarations.</summary>
    /// <param name="hex">Authenticated compact PageHeader.</param>
    /// <param name="dictionary">Whether the column expects a dictionary page.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("111502154200", false)]
    [Arguments("150012154200", false)]
    [Arguments("15001501154200", false)]
    [Arguments("15001582808040154200", false)]
    [Arguments("150015021100", false)]
    [Arguments("15001502150000", false)]
    [Arguments("15041502154200", false)]
    [Arguments(ValidHeader, true)]
    [Arguments("150015021542150000", false)]
    [Arguments("1500150215421100", false)]
    public async Task RejectsInconsistentHeader(string hex, bool dictionary)
    {
        var column = Column();
        var reader = new ParquetEncryptedPages(column, dictionary);
        var data = Frame(column, hex, dictionary, 0);
        await Assert.That(() => ReadPage(reader, data)).Throws<CryptographicException>();
    }

    /// <summary>Allows every representable data-page ordinal and rejects the next page.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EnforcesPageOrdinalLimit()
    {
        var column = Column();
        var reader = new ParquetEncryptedPages(column, false);
        for (var page = 0; page < PageCount; page++)
        {
            _ = ReadPage(reader, Frame(column, ValidHeader, false, page));
        }

        await Assert.That(() => ReadPage(reader, [])).Throws<CryptographicException>();
    }

    /// <summary>Creates the column identity used by each page.</summary>
    /// <returns>Column crypto context.</returns>
    private static ParquetEncryptedColumn Column() =>
        new(static _ => Key, ReadOnlyMemory<byte>.Empty, [], 0, 0, ParquetEncryptionAlgorithm.AesGcmV1, true);

    /// <summary>Wraps an authenticated header and one-byte body in a page frame.</summary>
    /// <param name="column">Column identity.</param>
    /// <param name="hex">Compact PageHeader.</param>
    /// <param name="dictionary">Whether the frame is a dictionary page.</param>
    /// <param name="page">Data-page ordinal.</param>
    /// <returns>The encrypted page bytes.</returns>
    private static byte[] Frame(ParquetEncryptedColumn column, string hex, bool dictionary, int page)
    {
        var headerModule = dictionary ? ParquetModule.DictionaryPageHeader : ParquetModule.DataPageHeader;
        var bodyModule = dictionary ? ParquetModule.DictionaryPage : ParquetModule.DataPage;
        return [.. ParquetCrypto.Encrypt(Convert.FromHexString(hex), Key, column.Aad(headerModule, page)), .. ParquetCrypto.Encrypt([1], Key, column.Aad(bodyModule, page))];
    }

    /// <summary>Reads a single frame from a fresh cursor.</summary>
    /// <param name="reader">Stateful page reader.</param>
    /// <param name="data">Encrypted frame.</param>
    /// <returns>The raw page size.</returns>
    private static int ReadPage(ParquetEncryptedPages reader, byte[] data)
    {
        var offset = 0;
        return reader.Read(data, ref offset).RawSize;
    }
}
