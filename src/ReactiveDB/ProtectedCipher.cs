// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Encrypts or decrypts the pages of one file under that file's derived key.</summary>
/// <remarks>Encryption numbers the pages itself, so one instance cannot use a nonce twice. Each written file has its own random salt and instance.</remarks>
internal sealed class ProtectedCipher : IDisposable
{
    /// <summary>Nonce length in bytes.</summary>
    internal const int NonceSize = 12;

    /// <summary>Authentication tag length in bytes.</summary>
    internal const int TagSize = 16;

    /// <summary>Stored bytes added to each page.</summary>
    internal const int Overhead = NonceSize + TagSize;

    /// <summary>Largest number of plaintext bytes in a page.</summary>
    internal const int PageCapacity = CheckpointPageFile.PageSize - Overhead;

    /// <summary>Bytes of the page number and page length after the file fields.</summary>
    private const int PositionSize = sizeof(long) + sizeof(int);

    /// <summary>Platform cipher.</summary>
    private readonly AesGcm _cipher;

    /// <summary>File fields followed by the current page number and length.</summary>
    private readonly byte[] _associated;

    /// <summary>Number of the next encrypted page.</summary>
    private long _next;

    /// <summary>Initializes a new instance of the <see cref="ProtectedCipher"/> class.</summary>
    /// <param name="key">Derived file key; the caller clears it.</param>
    /// <param name="fields">File fields bound to every page.</param>
    internal ProtectedCipher(ReadOnlySpan<byte> key, ReadOnlySpan<byte> fields)
    {
        _associated = new byte[fields.Length + PositionSize];
        fields.CopyTo(_associated);
        _cipher = new(key, TagSize);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _cipher.Dispose();

    /// <summary>Encrypts the next page as nonce, ciphertext and tag.</summary>
    /// <param name="plaintext">Page contents.</param>
    /// <param name="destination">Buffer that starts at the page.</param>
    /// <returns>Number of stored bytes.</returns>
    internal int Encrypt(ReadOnlySpan<byte> plaintext, Span<byte> destination)
    {
        var page = _next;
        _next = checked(page + 1);
        var nonce = destination[..NonceSize];
        nonce.Clear();
        BinaryPrimitives.WriteInt64LittleEndian(nonce[sizeof(int)..], page);
        var tag = destination.Slice(NonceSize + plaintext.Length, TagSize);
        _cipher.Encrypt(nonce, plaintext, destination.Slice(NonceSize, plaintext.Length), tag, Associate(page, plaintext.Length));
        return plaintext.Length + Overhead;
    }

    /// <summary>Authenticates and decrypts the page stored at a position.</summary>
    /// <param name="page">Expected page number.</param>
    /// <param name="stored">Nonce, ciphertext and tag.</param>
    /// <param name="plaintext">Destination of the same length as the ciphertext.</param>
    /// <exception cref="InvalidDataException">The page does not authenticate at this position.</exception>
    internal void Decrypt(long page, ReadOnlySpan<byte> stored, Span<byte> plaintext)
    {
        Span<byte> nonce = stackalloc byte[NonceSize];
        nonce.Clear();
        BinaryPrimitives.WriteInt64LittleEndian(nonce[sizeof(int)..], page);
        if (!stored[..NonceSize].SequenceEqual(nonce))
        {
            throw Invalid(page);
        }

        try
        {
            _cipher.Decrypt(nonce, stored[NonceSize..^TagSize], stored[^TagSize..], plaintext, Associate(page, plaintext.Length));
        }
        catch (AuthenticationTagMismatchException)
        {
            throw Invalid(page);
        }
    }

    /// <summary>Describes a rejected page without its contents.</summary>
    /// <param name="page">Page number.</param>
    /// <returns>The failure to throw.</returns>
    private static InvalidDataException Invalid(long page) => new($"Encrypted page {page} failed authentication.");

    /// <summary>Completes the associated data for one page.</summary>
    /// <param name="page">Page number.</param>
    /// <param name="length">Plaintext length.</param>
    /// <returns>Associated data valid until the next call.</returns>
    private byte[] Associate(long page, int length)
    {
        var position = _associated.AsSpan(_associated.Length - PositionSize);
        BinaryPrimitives.WriteInt64LittleEndian(position, page);
        BinaryPrimitives.WriteInt32LittleEndian(position[sizeof(long)..], length);
        return _associated;
    }
}
