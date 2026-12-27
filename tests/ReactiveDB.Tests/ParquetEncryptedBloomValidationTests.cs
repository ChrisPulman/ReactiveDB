// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Checks authenticated Bloom framing against its declared bitset and total lengths.</summary>
public sealed class ParquetEncryptedBloomValidationTests
{
    /// <summary>Offset field in column metadata.</summary>
    private const int BloomOffsetField = 14;

    /// <summary>Total length field in column metadata.</summary>
    private const int BloomLengthField = 15;

    /// <summary>One split-block Bloom filter.</summary>
    private const int BitsetBytes = 32;

    /// <summary>Public fixture credential.</summary>
    private static readonly byte[] Key = new byte[16];

    /// <summary>Accepts matching lengths and rejects inconsistent authenticated declarations.</summary>
    /// <param name="wrongCount">Whether the Bloom header declares the wrong bitset size.</param>
    /// <param name="wrongLength">Whether column metadata declares the wrong total size.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task ValidatesBloomLengths(bool wrongCount, bool wrongLength)
    {
        var column = new ParquetEncryptedColumn(static _ => Key, ReadOnlyMemory<byte>.Empty, [], 0, 0, ParquetEncryptionAlgorithm.AesGcmV1, true);
        var compact = Convert.FromHexString(wrongCount ? "153E00" : "154000");
        var header = ParquetCrypto.Encrypt(compact, Key, column.Aad(ParquetModule.BloomHeader));
        var bitset = ParquetCrypto.Encrypt(new byte[BitsetBytes], Key, column.Aad(ParquetModule.BloomBitset));
        await using var input = new MemoryStream([.. new byte[sizeof(int)], .. header, .. bitset]);
        var detail = new Dictionary<int, object> { [BloomOffsetField] = (long)sizeof(int), [BloomLengthField] = (long)header.Length + bitset.Length - (wrongLength ? 1 : 0) };

        if (wrongCount || wrongLength)
        {
            await Assert.That(async () => await Parquet.AuthenticateBloomAsync(input, detail, column, input.Length, CancellationToken.None)).Throws<CryptographicException>();
        }
        else
        {
            await Parquet.AuthenticateBloomAsync(input, detail, column, input.Length, CancellationToken.None);
            await Assert.That(input.Position).IsEqualTo(input.Length);
        }
    }
}
