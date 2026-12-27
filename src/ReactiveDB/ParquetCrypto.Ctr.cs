// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Implements the Parquet CTR framing for pages with externally verified integrity.</summary>
internal static partial class ParquetCrypto
{
    /// <summary>Size of the length and nonce framing for CTR page bodies.</summary>
    internal const int CtrOverhead = sizeof(int) + NonceSize;

    /// <summary>Size of one AES block.</summary>
    private const int BlockSize = NonceSize + sizeof(uint);

    /// <summary>Size of a block-aligned work buffer for generating counter blocks.</summary>
    private const int CounterBufferSize = 4096;

    /// <summary>Encrypts a page body using standard Parquet CTR framing.</summary>
    /// <param name="plaintext">Compressed page bytes.</param>
    /// <param name="key">AES key.</param>
    /// <returns>Length-prefixed nonce and ciphertext.</returns>
    internal static byte[] EncryptCtr(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> key)
    {
        var framed = new byte[checked(plaintext.Length + CtrOverhead)];
        BinaryPrimitives.WriteInt32LittleEndian(framed, framed.Length - sizeof(int));
        var nonce = framed.AsSpan(sizeof(int), NonceSize);
        RandomNumberGenerator.Fill(nonce);
        TransformCtr(nonce, plaintext, framed.AsSpan(CtrOverhead), key);
        return framed;
    }

    /// <summary>Decrypts a CTR page from a file whose trusted digest has already been verified.</summary>
    /// <param name="payload">Nonce and encrypted page bytes.</param>
    /// <param name="key">AES key.</param>
    /// <returns>The compressed page bytes.</returns>
    internal static byte[] DecryptCtr(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> key)
    {
        var plaintext = new byte[payload.Length - NonceSize];
        TransformCtr(payload[..NonceSize], payload[NonceSize..], plaintext, key);
        return plaintext;
    }

    /// <summary>Applies the AES counter-mode transform without padding.</summary>
    /// <param name="nonce">Per-module nonce.</param>
    /// <param name="input">Bytes to transform.</param>
    /// <param name="output">Equally sized destination.</param>
    /// <param name="key">AES key.</param>
    private static void TransformCtr(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> input, Span<byte> output, ReadOnlySpan<byte> key)
    {
        using var aes = Aes.Create();
        var keyCopy = key.ToArray();
        try
        {
            aes.Key = keyCopy;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyCopy);
        }

        Span<byte> counters = stackalloc byte[CounterBufferSize];
        Span<byte> mask = stackalloc byte[CounterBufferSize];
        try
        {
            ApplyCtrBlocks(aes, nonce, input, output, counters, mask);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(mask);
        }
    }

    /// <summary>Encrypts counter blocks in batches before applying the mask.</summary>
    /// <param name="aes">Configured AES provider.</param>
    /// <param name="nonce">Per-module nonce.</param>
    /// <param name="input">Source bytes.</param>
    /// <param name="output">Destination bytes.</param>
    /// <param name="counters">Scratch space for the IV sequence.</param>
    /// <param name="mask">Scratch space for encrypted IVs.</param>
    private static void ApplyCtrBlocks(Aes aes, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> input, Span<byte> output, Span<byte> counters, Span<byte> mask)
    {
        uint counter = 1;
        for (var start = 0; start < input.Length; start += CounterBufferSize)
        {
            var length = Math.Min(CounterBufferSize, input.Length - start);
            var paddedLength = ((length + BlockSize - 1) / BlockSize) * BlockSize;
            for (var offset = 0; offset < paddedLength; offset += BlockSize)
            {
                nonce.CopyTo(counters[offset..]);
                BinaryPrimitives.WriteUInt32BigEndian(counters[(offset + NonceSize)..], counter);
                counter++;
            }

            _ = aes.EncryptEcb(counters[..paddedLength], mask, PaddingMode.None);
            for (var offset = 0; offset < length; offset++)
            {
                output[start + offset] = (byte)(input[start + offset] ^ mask[offset]);
            }
        }
    }
}
