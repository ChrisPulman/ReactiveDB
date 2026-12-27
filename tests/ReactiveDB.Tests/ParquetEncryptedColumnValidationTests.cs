// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Rejects inconsistent encrypted column descriptors before reading the schema or rows.</summary>
public sealed class ParquetEncryptedColumnValidationTests
{
    /// <summary>Footer length and trailing magic.</summary>
    private const int TrailerBytes = sizeof(int) * 2;

    /// <summary>Public fixture credential.</summary>
    private static readonly byte[] Key = new byte[16];

    /// <summary>Requires consistent key selection and encrypted metadata fields.</summary>
    /// <param name="hex">Compact FileMetaData with a malformed column.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("491C191C9800000000")]
    [Arguments("491C191C8C00000000")]
    [Arguments("491C191C8C3C0000000000")]
    [Arguments("491C191C18007C1C0000000000")]
    [Arguments("491C191C8C1C000011000000")]
    [Arguments("491C191C8C2C28000000000000")]
    public async Task RejectsInconsistentColumn(string hex)
    {
        await using var input = FileWithMetadata(Convert.FromHexString(hex));
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key };
        await using var rows = Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();
    }

    /// <summary>Rejects extra bytes after the complete footer module.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsTrailingFooterModuleBytes()
    {
        await using var input = FileWithMetadata([0], true);
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key };
        await using var rows = Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();
    }

    /// <summary>Constructs an encrypted footer using the standard module identity.</summary>
    /// <param name="metadata">Serialized FileMetaData.</param>
    /// <param name="trailing">Whether to append an invalid trailing byte.</param>
    /// <returns>A caller-owned encrypted-footer file.</returns>
    private static MemoryStream FileWithMetadata(byte[] metadata, bool trailing = false)
    {
        var envelope = Convert.FromHexString("1C1C280149000000");
        var aad = ParquetCrypto.ModuleAad("I"u8, ParquetModule.Footer);
        var module = ParquetCrypto.Encrypt(metadata, Key, aad);
        byte[] footer = trailing ? [.. envelope, .. module, 0] : [.. envelope, .. module];
        byte[] bytes = [.. "PARE"u8, .. footer, .. new byte[sizeof(int)], .. "PARE"u8];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(bytes.Length - TrailerBytes), footer.Length);
        return new(bytes, writable: false);
    }
}
