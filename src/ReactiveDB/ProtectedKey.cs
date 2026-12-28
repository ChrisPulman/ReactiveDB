// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Owns one random data key until it is erased.</summary>
/// <param name="id">Public identity of the key.</param>
/// <param name="bytes">Pinned key bytes owned by this instance.</param>
internal sealed class ProtectedKey(Guid id, byte[] bytes)
{
    /// <summary>Key length in bytes.</summary>
    internal const int Size = 32;

    /// <summary>Whether the bytes have been cleared.</summary>
    private bool _erased;

    /// <summary>Gets the public identity of the key.</summary>
    internal Guid Id => id;

    /// <summary>Creates a random data key.</summary>
    /// <returns>The owned key.</returns>
    internal static ProtectedKey Create()
    {
        var bytes = Allocate();
        RandomNumberGenerator.Fill(bytes);
        return new(Guid.NewGuid(), bytes);
    }

    /// <summary>Allocates a buffer that the garbage collector never copies.</summary>
    /// <returns>Cleared key buffer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Allocate() => GC.AllocateArray<byte>(Size, pinned: true);

    /// <summary>Copies the key into an envelope buffer.</summary>
    /// <param name="destination">Buffer that the caller clears.</param>
    internal void CopyTo(Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(_erased, this);
        bytes.CopyTo(destination);
    }

    /// <summary>Derives the cipher of one file from this key and the file's random salt.</summary>
    /// <param name="head">File head with the salt and all associated fields.</param>
    /// <returns>Cipher for that file only.</returns>
    internal ProtectedCipher Derive(ProtectedHead head)
    {
        ObjectDisposedException.ThrowIf(_erased, this);
        Span<byte> key = stackalloc byte[Size];
        try
        {
            HKDF.DeriveKey(HashAlgorithmName.SHA256, bytes, key, head.Salt, head.Fields);
            return new(key, head.Fields);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Clears the key bytes.</summary>
    internal void Erase()
    {
        _erased = true;
        CryptographicOperations.ZeroMemory(bytes);
    }
}
