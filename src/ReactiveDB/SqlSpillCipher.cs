// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Encrypts the blocks of one temporary query file under a random key that is never stored.</summary>
/// <remarks>The nonce is the block's file offset. A spill file only grows, so an offset is written at most once under its key.</remarks>
internal sealed class SqlSpillCipher : IDisposable
{
    /// <summary>Block length followed by the authentication tag.</summary>
    internal const int HeaderLength = sizeof(int) + ProtectedCipher.TagSize;

    /// <summary>Platform cipher.</summary>
    private readonly AesGcm _cipher;

    /// <summary>File owner.</summary>
    private readonly Guid _owner;

    /// <summary>Initializes a new instance of the <see cref="SqlSpillCipher"/> class.</summary>
    /// <param name="owner">Identity of the temporary file.</param>
    internal SqlSpillCipher(Guid owner)
    {
        _owner = owner;
        Span<byte> key = stackalloc byte[ProtectedKey.Size];
        RandomNumberGenerator.Fill(key);
        try
        {
            _cipher = new(key, ProtectedCipher.TagSize);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _cipher.Dispose();

    /// <summary>Encrypts and appends one block.</summary>
    /// <param name="stream">Temporary file at its end.</param>
    /// <param name="offset">Offset of the block, larger than every earlier one.</param>
    /// <param name="plaintext">Block contents.</param>
    internal void Write(FileStream stream, long offset, ReadOnlySpan<byte> plaintext)
    {
        var size = HeaderLength + plaintext.Length;
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        var frame = buffer.AsSpan(0, size);
        BinaryPrimitives.WriteInt32LittleEndian(frame, plaintext.Length);
        Span<byte> nonce = stackalloc byte[ProtectedCipher.NonceSize];
        Nonce(nonce, offset);
        Span<byte> associated = stackalloc byte[CheckpointPageFile.GuidSize + sizeof(int)];
        Associate(associated, plaintext.Length);
        _cipher.Encrypt(nonce, plaintext, frame[HeaderLength..], frame[sizeof(int)..HeaderLength], associated);
        stream.Write(frame);
        ArrayPool<byte>.Shared.Return(buffer);
    }

    /// <summary>Authenticates and decrypts one block in place.</summary>
    /// <param name="offset">Offset of the block.</param>
    /// <param name="header">Stored length and tag.</param>
    /// <param name="block">Ciphertext, replaced by the plaintext.</param>
    /// <exception cref="InvalidDataException">The block was modified or moved.</exception>
    internal void Decrypt(long offset, ReadOnlySpan<byte> header, byte[] block)
    {
        Span<byte> nonce = stackalloc byte[ProtectedCipher.NonceSize];
        Nonce(nonce, offset);
        Span<byte> associated = stackalloc byte[CheckpointPageFile.GuidSize + sizeof(int)];
        Associate(associated, block.Length);
        try
        {
            _cipher.Decrypt(nonce, block, header[sizeof(int)..], block, associated);
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new InvalidDataException("Sort spill block failed authentication.");
        }
    }

    /// <summary>Encodes the nonce of an offset.</summary>
    /// <param name="nonce">Destination.</param>
    /// <param name="offset">Block offset.</param>
    private static void Nonce(Span<byte> nonce, long offset)
    {
        nonce.Clear();
        BinaryPrimitives.WriteInt64LittleEndian(nonce[sizeof(int)..], offset);
    }

    /// <summary>Encodes the file owner and block length.</summary>
    /// <param name="associated">Destination.</param>
    /// <param name="length">Block length.</param>
    private void Associate(Span<byte> associated, int length)
    {
        _ = _owner.TryWriteBytes(associated);
        BinaryPrimitives.WriteInt32LittleEndian(associated[CheckpointPageFile.GuidSize..], length);
    }
}
