// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Frames and authenticates Parquet modular encryption buffers.</summary>
internal static partial class ParquetCrypto
{
    /// <summary>Size of the module nonce in bytes.</summary>
    internal const int NonceSize = 12;

    /// <summary>Size of the GCM authentication tag in bytes.</summary>
    internal const int TagSize = 16;

    /// <summary>Size of a length-prefixed GCM frame without any page data.</summary>
    internal const int GcmOverhead = sizeof(int) + NonceSize + TagSize;

    /// <summary>Maximum plaintext payload size of a module.</summary>
    internal const int MaximumModuleBytes = 67_108_864;

    /// <summary>Minimum supported AES key length in bytes.</summary>
    private const int Aes128Bytes = 16;

    /// <summary>AES-192 key length in bytes.</summary>
    private const int Aes192Bytes = 24;

    /// <summary>Maximum supported AES key length in bytes.</summary>
    private const int Aes256Bytes = 32;

    /// <summary>Offset of the column ordinal in a module AAD suffix.</summary>
    private const int ColumnAadOffset = sizeof(byte) + sizeof(short);

    /// <summary>Offset of the data page ordinal in a module AAD suffix.</summary>
    private const int PageAadOffset = ColumnAadOffset + sizeof(short);

    /// <summary>Resolves one key without carrying host exception details into diagnostics.</summary>
    /// <param name="resolver">Host key callback.</param>
    /// <param name="keyMetadata">Opaque key lookup metadata from the file or writer.</param>
    /// <returns>The host-owned immutable key bytes.</returns>
    /// <exception cref="InvalidOperationException">The key is unavailable.</exception>
    /// <exception cref="CryptographicException">The key size is invalid.</exception>
    /// <exception cref="OperationCanceledException">The host canceled key resolution.</exception>
    internal static ReadOnlyMemory<byte> ResolveKey(ParquetKeyResolver? resolver, ReadOnlyMemory<byte> keyMetadata)
    {
        ReadOnlyMemory<byte>? key;
        try
        {
            key = resolver?.Invoke(keyMetadata);
        }
        catch (OperationCanceledException exception)
        {
            throw new OperationCanceledException(exception.CancellationToken);
        }
        catch (Exception)
        {
            throw KeyRequired();
        }

        if (key is null)
        {
            throw KeyRequired();
        }

        return key.Value.Length is Aes128Bytes or Aes192Bytes or Aes256Bytes ? key.Value : throw AuthenticationError();
    }

    /// <summary>Creates an error for an unavailable host key.</summary>
    /// <returns>The sanitized exception.</returns>
    internal static InvalidOperationException KeyRequired() =>
        new("ParquetKeyRequired: a host-provided key is required.");

    /// <summary>Creates an error for malformed or unauthenticated encrypted data.</summary>
    /// <returns>The sanitized exception.</returns>
    internal static CryptographicException AuthenticationError() =>
        new("ParquetAuthenticationFailed: file authentication failed.");

    /// <summary>Encodes the file and module identities for GCM authentication.</summary>
    /// <param name="fileAad">Application prefix followed by the file identifier.</param>
    /// <param name="module">Module kind.</param>
    /// <param name="rowGroup">Zero-based row group ordinal.</param>
    /// <param name="column">Zero-based physical column ordinal.</param>
    /// <param name="page">Zero-based data page ordinal.</param>
    /// <returns>The full AAD bytes for the module.</returns>
    internal static byte[] ModuleAad(ReadOnlySpan<byte> fileAad, ParquetModule module, int rowGroup = 0, int column = 0, int page = 0)
    {
        var hasPage = module is ParquetModule.DataPage or ParquetModule.DataPageHeader;
        var ordinalLength = hasPage ? PageAadOffset + sizeof(short) : PageAadOffset;
        var length = module == ParquetModule.Footer ? sizeof(byte) : ordinalLength;
        var aad = new byte[fileAad.Length + length];
        fileAad.CopyTo(aad);
        var suffix = aad.AsSpan(fileAad.Length);
        suffix[0] = (byte)module;
        if (module != ParquetModule.Footer)
        {
            BinaryPrimitives.WriteInt16LittleEndian(suffix[1..], Ordinal(rowGroup));
            BinaryPrimitives.WriteInt16LittleEndian(suffix[ColumnAadOffset..], Ordinal(column));
        }

        if (hasPage)
        {
            BinaryPrimitives.WriteInt16LittleEndian(suffix[PageAadOffset..], Ordinal(page));
        }

        return aad;
    }

    /// <summary>Encrypts a complete GCM module.</summary>
    /// <param name="plaintext">Module data.</param>
    /// <param name="key">AES key.</param>
    /// <param name="aad">Module identity.</param>
    /// <returns>Length, nonce, ciphertext and tag.</returns>
    internal static byte[] Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> key, ReadOnlySpan<byte> aad)
    {
        var framed = new byte[checked(plaintext.Length + GcmOverhead)];
        BinaryPrimitives.WriteInt32LittleEndian(framed, framed.Length - sizeof(int));
        var payload = framed.AsSpan(sizeof(int));
        RandomNumberGenerator.Fill(payload[..NonceSize]);
        using var gcm = new AesGcm(key, TagSize);
        gcm.Encrypt(payload[..NonceSize], plaintext, payload[NonceSize..^TagSize], payload[^TagSize..], aad);
        return framed;
    }

    /// <summary>Signs a plaintext footer with the Parquet GCM signature.</summary>
    /// <param name="plaintext">Serialized footer.</param>
    /// <param name="key">AES key.</param>
    /// <param name="aad">Footer identity.</param>
    /// <returns>The nonce and tag.</returns>
    internal static byte[] Sign(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> key, ReadOnlySpan<byte> aad)
    {
        var framed = Encrypt(plaintext, key, aad);
        var signature = new byte[NonceSize + TagSize];
        framed.AsSpan(sizeof(int), NonceSize).CopyTo(signature);
        framed.AsSpan(^TagSize).CopyTo(signature.AsSpan(NonceSize));
        return signature;
    }

    /// <summary>Verifies a plaintext footer signature before its metadata is used.</summary>
    /// <param name="plaintext">Serialized footer.</param>
    /// <param name="signature">Stored nonce and tag.</param>
    /// <param name="key">AES key.</param>
    /// <param name="aad">Footer identity.</param>
    /// <exception cref="CryptographicException">Authentication failed.</exception>
    internal static void VerifySignature(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> signature, ReadOnlySpan<byte> key, ReadOnlySpan<byte> aad)
    {
        if (signature.Length != NonceSize + TagSize)
        {
            throw AuthenticationError();
        }

        var ciphertext = new byte[plaintext.Length];
        Span<byte> tag = stackalloc byte[TagSize];
        using var gcm = new AesGcm(key, TagSize);
        gcm.Encrypt(signature[..NonceSize], plaintext, ciphertext, tag, aad);
        if (!CryptographicOperations.FixedTimeEquals(tag, signature[NonceSize..]))
        {
            throw AuthenticationError();
        }
    }

    /// <summary>Reads one bounded length-prefixed module.</summary>
    /// <param name="source">Available wire bytes.</param>
    /// <param name="offset">Current module offset, advanced past the frame.</param>
    /// <param name="overhead">Nonce and authentication tag size.</param>
    /// <returns>The frame payload.</returns>
    /// <exception cref="CryptographicException">Authentication failed.</exception>
    internal static ReadOnlySpan<byte> TakeFrame(ReadOnlySpan<byte> source, ref int offset, int overhead = NonceSize + TagSize)
    {
        if ((uint)offset > (uint)source.Length || source.Length - offset < sizeof(int))
        {
            throw AuthenticationError();
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(source[offset..]);
        offset += sizeof(int);
        if (length < overhead || length - overhead > MaximumModuleBytes || length > source.Length - offset)
        {
            throw AuthenticationError();
        }

        var payload = source.Slice(offset, length);
        offset += length;
        return payload;
    }

    /// <summary>Authenticates and decrypts a GCM module.</summary>
    /// <param name="payload">Nonce, ciphertext and tag.</param>
    /// <param name="key">AES key.</param>
    /// <param name="aad">Module identity.</param>
    /// <returns>The authenticated plaintext.</returns>
    /// <exception cref="CryptographicException">Authentication failed.</exception>
    internal static byte[] Decrypt(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> key, ReadOnlySpan<byte> aad)
    {
        var plaintext = new byte[payload.Length - NonceSize - TagSize];
        try
        {
            using var gcm = new AesGcm(key, TagSize);
            gcm.Decrypt(payload[..NonceSize], payload[NonceSize..^TagSize], payload[^TagSize..], plaintext, aad);
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw AuthenticationError();
        }

        return plaintext;
    }

    /// <summary>Narrows a module ordinal to the 16 bits stored by the format.</summary>
    /// <param name="value">Zero-based ordinal.</param>
    /// <returns>The stored ordinal.</returns>
    /// <exception cref="NotSupportedException">The ordinal is outside the format range.</exception>
    private static short Ordinal(int value) => value <= short.MaxValue
        ? (short)value
        : throw new NotSupportedException(
            "Parquet encryption supports at most 32768 row groups, columns, and pages in a column chunk. Increase the row group size or write more files.");
}
