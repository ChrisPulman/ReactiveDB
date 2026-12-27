// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Reads one chunk's authenticated page headers and bodies in physical order.</summary>
/// <param name="column">Column crypto state.</param>
/// <param name="dictionary">Whether the chunk begins with a dictionary page.</param>
internal sealed class ParquetEncryptedPages(ParquetEncryptedColumn column, bool dictionary)
{
    /// <summary>Dictionary PageType in the compact header.</summary>
    private const int DictionaryPageKind = 2;

    /// <summary>Expanded payload size in PageHeader.</summary>
    private const int RawSizeField = 2;

    /// <summary>Stored payload size in PageHeader.</summary>
    private const int StoredSizeField = 3;

    /// <summary>CRC in PageHeader.</summary>
    private const int ChecksumField = 4;

    /// <summary>Host-owned column key.</summary>
    private readonly ReadOnlyMemory<byte> _key = column.GetKey();

    /// <summary>Whether the next module contains the dictionary page.</summary>
    private bool _dictionary = dictionary;

    /// <summary>Ordinal of the next data page.</summary>
    private int _page;

    /// <summary>Reads one authenticated page header and its compressed body.</summary>
    /// <param name="data">The encrypted chunk.</param>
    /// <param name="offset">The read cursor, advanced past the page.</param>
    /// <returns>Page header, compressed body and expanded size.</returns>
    /// <exception cref="CryptographicException">The page size, framing or authentication tag is invalid.</exception>
    internal (Dictionary<int, object> Header, byte[] Body, int RawSize) Read(byte[] data, ref int offset)
    {
        if (_page > short.MaxValue)
        {
            throw ParquetCrypto.AuthenticationError();
        }

        var headerModule = _dictionary ? ParquetModule.DictionaryPageHeader : ParquetModule.DataPageHeader;
        var bodyModule = _dictionary ? ParquetModule.DictionaryPage : ParquetModule.DataPage;
        var headerBytes = ParquetCrypto.Decrypt(ParquetCrypto.TakeFrame(data, ref offset), _key.Span, column.Aad(headerModule, _page));
        var header = Parquet.ReadAuthenticatedCompact(headerBytes);
        var start = offset;
        var ctr = column.Algorithm == ParquetEncryptionAlgorithm.AesGcmCtrV1;
        var overhead = ctr ? ParquetCrypto.NonceSize : ParquetCrypto.NonceSize + ParquetCrypto.TagSize;
        var module = ParquetCrypto.TakeFrame(data, ref offset, overhead);
        var rawSize = ValidateHeader(header, data.AsSpan(start, offset - start), _dictionary);
        var body = ctr ? ParquetCrypto.DecryptCtr(module, _key.Span) : ParquetCrypto.Decrypt(module, _key.Span, column.Aad(bodyModule, _page));
        _page += _dictionary ? 0 : 1;
        _dictionary = false;
        return (header, body, rawSize);
    }

    /// <summary>Checks the authenticated header against actual page framing.</summary>
    /// <param name="header">Authenticated page metadata.</param>
    /// <param name="wireBody">Stored page body including frame.</param>
    /// <param name="expectsDictionary">Whether this page is the column dictionary.</param>
    /// <returns>Uncompressed page size.</returns>
    /// <exception cref="CryptographicException">Page framing disagrees with its header.</exception>
    private static int ValidateHeader(Dictionary<int, object> header, ReadOnlySpan<byte> wireBody, bool expectsDictionary)
    {
        if (header.GetValueOrDefault(1) is not int kind || expectsDictionary != (kind == DictionaryPageKind)
            || header.GetValueOrDefault(RawSizeField) is not int rawSize || rawSize is < 0 or > ParquetCrypto.MaximumModuleBytes
            || header.GetValueOrDefault(StoredSizeField) is not int declaredSize || declaredSize != wireBody.Length)
        {
            throw ParquetCrypto.AuthenticationError();
        }

        if (!IsChecksumValid(header, wireBody))
        {
            throw ParquetCrypto.AuthenticationError();
        }

        return rawSize;
    }

    /// <summary>Checks any stored checksum over the stored page body.</summary>
    /// <param name="header">Authenticated page metadata.</param>
    /// <param name="wireBody">Stored page body including frame.</param>
    /// <returns>Whether the checksum is absent or valid.</returns>
    private static bool IsChecksumValid(Dictionary<int, object> header, ReadOnlySpan<byte> wireBody) =>
        !header.TryGetValue(ChecksumField, out var crc) || (crc is int checksum && unchecked((uint)checksum) == ParquetGzip.Checksum(wireBody));
}
