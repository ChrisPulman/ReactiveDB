// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB;

/// <summary>Encodes and opens the versioned envelope that stores wrapped data keys.</summary>
internal static class ProtectedEnvelope
{
    /// <summary>Field offset.</summary>
    internal const int CountOffset = 2;

    /// <summary>Field offset.</summary>
    internal const int KeyIdLengthOffset = 4;

    /// <summary>Field offset.</summary>
    internal const int ReservedOffset = 6;

    /// <summary>Field offset.</summary>
    internal const int RevisionOffset = 8;

    /// <summary>Field offset.</summary>
    internal const int SaltOffset = 16;

    /// <summary>Field offset.</summary>
    internal const int NonceOffset = 48;

    /// <summary>Field offset.</summary>
    internal const int TagOffset = NonceOffset + ProtectedCipher.NonceSize;

    /// <summary>Offset of the data key identities, followed by the wrapped keys and the wrapping key identifier.</summary>
    internal const int EntriesOffset = TagOffset + ProtectedCipher.TagSize;

    /// <summary>Envelope version.</summary>
    private const ushort Version = 1;

    /// <summary>Largest number of data keys.</summary>
    private const int MaximumKeys = 2;

    /// <summary>Largest wrapping key identifier in UTF-8 bytes.</summary>
    private const int MaximumKeyId = 256;

    /// <summary>Strict UTF-8 without replacement characters.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Encodes a wrapping key identifier.</summary>
    /// <param name="keyId">Identifier from the host.</param>
    /// <returns>UTF-8 bytes.</returns>
    /// <exception cref="ArgumentException">The identifier is blank, too long or not valid text.</exception>
    internal static byte[] EncodeKeyId(string keyId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);
        var bytes = Utf8.GetBytes(keyId);
        return bytes.Length <= MaximumKeyId ? bytes : throw new ArgumentException("A key identifier can have at most 256 UTF-8 bytes.", nameof(keyId));
    }

    /// <summary>Wraps data keys with a fresh salt and nonce.</summary>
    /// <param name="wrappingKey">Host key; the caller clears it.</param>
    /// <param name="keyId">Identifier of the wrapping key.</param>
    /// <param name="identity">Database identity.</param>
    /// <param name="revision">Envelope revision.</param>
    /// <param name="keys">One or two data keys, active key first.</param>
    /// <returns>The keys with their encoded envelope.</returns>
    internal static ProtectedKeys Seal(byte[] wrappingKey, string keyId, Guid identity, long revision, params ProtectedKey[] keys)
    {
        var name = EncodeKeyId(keyId);
        var wrappedOffset = EntriesOffset + (keys.Length * CheckpointPageFile.GuidSize);
        var wrappedSize = keys.Length * ProtectedKey.Size;
        var bytes = new byte[wrappedOffset + wrappedSize + name.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, Version);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(CountOffset), (ushort)keys.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(KeyIdLengthOffset), (ushort)name.Length);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(RevisionOffset), revision);
        RandomNumberGenerator.Fill(bytes.AsSpan(SaltOffset, TagOffset - SaltOffset));
        name.CopyTo(bytes.AsSpan(wrappedOffset + wrappedSize));
        Span<byte> plaintext = stackalloc byte[MaximumKeys * ProtectedKey.Size];
        try
        {
            for (var index = 0; index < keys.Length; index++)
            {
                _ = keys[index].Id.TryWriteBytes(bytes.AsSpan(EntriesOffset + (index * CheckpointPageFile.GuidSize)));
                keys[index].CopyTo(plaintext[(index * ProtectedKey.Size)..]);
            }

            var associated = Associate(identity, bytes, wrappedOffset, wrappedSize);
            using var cipher = CreateCipher(wrappingKey, identity, bytes);
            cipher.Encrypt(
                bytes.AsSpan(NonceOffset, ProtectedCipher.NonceSize),
                plaintext[..wrappedSize],
                bytes.AsSpan(wrappedOffset, wrappedSize),
                bytes.AsSpan(TagOffset, ProtectedCipher.TagSize),
                associated);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        return new(keyId, revision, keys, bytes);
    }

    /// <summary>Validates the envelope framing and cuts off its zero padding.</summary>
    /// <param name="stored">Envelope region of a checkpoint head.</param>
    /// <param name="keyId">Receives the identifier of the wrapping key.</param>
    /// <returns>The exact envelope bytes.</returns>
    /// <exception cref="InvalidDataException">The envelope is damaged or has an unsupported version.</exception>
    internal static byte[] Read(ReadOnlySpan<byte> stored, out string keyId)
    {
        if (BinaryPrimitives.ReadUInt16LittleEndian(stored) != Version)
        {
            throw new InvalidDataException("Unsupported key envelope version.");
        }

        var count = BinaryPrimitives.ReadUInt16LittleEndian(stored[CountOffset..]);
        var name = BinaryPrimitives.ReadUInt16LittleEndian(stored[KeyIdLengthOffset..]);
        if (count is 0 or > MaximumKeys || name is 0 or > MaximumKeyId || stored[ReservedOffset] != 0 || stored[ReservedOffset + 1] != 0)
        {
            throw Damaged();
        }

        var nameOffset = EntriesOffset + (count * (CheckpointPageFile.GuidSize + ProtectedKey.Size));
        if (stored[(nameOffset + name)..].ContainsAnyExcept((byte)0))
        {
            throw Damaged();
        }

        try
        {
            keyId = Utf8.GetString(stored.Slice(nameOffset, name));
        }
        catch (DecoderFallbackException)
        {
            throw Damaged();
        }

        return stored[..(nameOffset + name)].ToArray();
    }

    /// <summary>Authenticates an envelope and unwraps its data keys.</summary>
    /// <param name="wrappingKey">Host key; the caller clears it.</param>
    /// <param name="keyId">Identifier of the wrapping key.</param>
    /// <param name="identity">Database identity of the file.</param>
    /// <param name="bytes">Validated envelope bytes.</param>
    /// <returns>Owned data keys.</returns>
    /// <exception cref="DatabaseKeyException">The key is wrong or the envelope was modified.</exception>
    internal static ProtectedKeys Open(byte[] wrappingKey, string keyId, Guid identity, byte[] bytes)
    {
        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(CountOffset));
        var wrappedOffset = EntriesOffset + (count * CheckpointPageFile.GuidSize);
        var wrappedSize = count * ProtectedKey.Size;
        Span<byte> plaintext = stackalloc byte[MaximumKeys * ProtectedKey.Size];
        try
        {
            var associated = Associate(identity, bytes, wrappedOffset, wrappedSize);
            using var cipher = CreateCipher(wrappingKey, identity, bytes);
            cipher.Decrypt(
                bytes.AsSpan(NonceOffset, ProtectedCipher.NonceSize),
                bytes.AsSpan(wrappedOffset, wrappedSize),
                bytes.AsSpan(TagOffset, ProtectedCipher.TagSize),
                plaintext[..wrappedSize],
                associated);
            var keys = new ProtectedKey[count];
            for (var index = 0; index < count; index++)
            {
                var key = ProtectedKey.Allocate();
                plaintext.Slice(index * ProtectedKey.Size, ProtectedKey.Size).CopyTo(key);
                keys[index] = new(new(bytes.AsSpan(EntriesOffset + (index * CheckpointPageFile.GuidSize), CheckpointPageFile.GuidSize)), key);
            }

            return new(keyId, BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(RevisionOffset)), keys, bytes);
        }
        catch (AuthenticationTagMismatchException)
        {
            throw DatabaseKeyException.Rejected();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>Creates the failure for a damaged envelope.</summary>
    /// <returns>The failure to throw.</returns>
    private static InvalidDataException Damaged() => new("Damaged key envelope.");

    /// <summary>Derives a single-use wrapping cipher from the host key and the envelope salt.</summary>
    /// <param name="wrappingKey">Host key.</param>
    /// <param name="identity">Database identity.</param>
    /// <param name="bytes">Envelope with its salt.</param>
    /// <returns>Cipher for this envelope only.</returns>
    private static AesGcm CreateCipher(byte[] wrappingKey, Guid identity, byte[] bytes)
    {
        Span<byte> key = stackalloc byte[ProtectedKey.Size];
        try
        {
            HKDF.DeriveKey(HashAlgorithmName.SHA256, wrappingKey, key, bytes.AsSpan(SaltOffset, NonceOffset - SaltOffset), identity.ToByteArray());
            return new(key, ProtectedCipher.TagSize);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Binds the database identity and every envelope field except the wrapped keys and their tag.</summary>
    /// <param name="identity">Database identity.</param>
    /// <param name="bytes">Envelope bytes.</param>
    /// <param name="wrappedOffset">Position of the wrapped keys.</param>
    /// <param name="wrappedSize">Length of the wrapped keys.</param>
    /// <returns>Associated data.</returns>
    private static byte[] Associate(Guid identity, byte[] bytes, int wrappedOffset, int wrappedSize)
    {
        var associated = new byte[CheckpointPageFile.GuidSize + bytes.Length];
        _ = identity.TryWriteBytes(associated);
        var fields = associated.AsSpan(CheckpointPageFile.GuidSize);
        bytes.CopyTo(fields);
        fields.Slice(TagOffset, ProtectedCipher.TagSize).Clear();
        fields.Slice(wrappedOffset, wrappedSize).Clear();
        return associated;
    }
}
