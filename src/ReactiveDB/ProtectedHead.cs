// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Clear-text head of an encrypted file. Its fields are associated data of every page.</summary>
/// <remarks>
/// A checkpoint head is one 16 KiB page that keeps the position and checksum rules of an <c>RDBRX003</c> superblock and declares major
/// version 4, so earlier releases report an unsupported version. A journal head has the same fields without a key envelope.
/// </remarks>
internal sealed class ProtectedHead
{
    /// <summary>Bytes bound to every page.</summary>
    internal const int FieldsSize = 128;

    /// <summary>Bytes of a journal head, and the offset of the envelope in a checkpoint head.</summary>
    internal const int JournalSize = FieldsSize + SHA256.HashSizeInBytes;

    /// <summary>Major format generation of encrypted checkpoints.</summary>
    internal const ushort MajorFormat = 4;

    /// <summary>Field offset.</summary>
    internal const int LengthOffset = 40;

    /// <summary>Field offset.</summary>
    internal const int KeyOffset = 48;

    /// <summary>Field offset.</summary>
    internal const int SaltOffset = 64;

    /// <summary>Field offset.</summary>
    internal const int RoleOffset = 96;

    /// <summary>Field offset.</summary>
    internal const int RevisionOffset = 98;

    /// <summary>Field offset.</summary>
    internal const int LayoutOffset = 100;

    /// <summary>Field offset.</summary>
    internal const int ReservedOffset = 102;

    /// <summary>Encrypted content revision.</summary>
    private const ushort Revision = 1;

    /// <summary>Salt length in bytes.</summary>
    private const int SaltSize = 32;

    /// <summary>Smallest number of content pages in a checkpoint, so that earlier releases accept the file length and reject the version.</summary>
    private const int MinimumPages = 2;

    /// <summary>Initializes a new instance of the <see cref="ProtectedHead"/> class.</summary>
    /// <param name="bytes">Complete head.</param>
    private ProtectedHead(byte[] bytes) => Bytes = bytes;

    /// <summary>Gets the complete head.</summary>
    internal byte[] Bytes { get; }

    /// <summary>Gets the fields bound to every page.</summary>
    internal ReadOnlySpan<byte> Fields => Bytes.AsSpan(0, FieldsSize);

    /// <summary>Gets the random salt of the file key.</summary>
    internal ReadOnlySpan<byte> Salt => Bytes.AsSpan(SaltOffset, SaltSize);

    /// <summary>Gets the database identity.</summary>
    internal Guid Identity => new(Bytes.AsSpan(CheckpointPageFile.IdentityOffset, CheckpointPageFile.GuidSize));

    /// <summary>Gets the checkpoint generation or journal commit.</summary>
    internal long Generation => BinaryPrimitives.ReadInt64LittleEndian(Bytes.AsSpan(CheckpointPageFile.GenerationOffset));

    /// <summary>Gets the identity of the data key.</summary>
    internal Guid KeyId => new(Bytes.AsSpan(KeyOffset, CheckpointPageFile.GuidSize));

    /// <summary>Gets the plaintext checkpoint format.</summary>
    internal CheckpointLayout Layout => (CheckpointLayout)BinaryPrimitives.ReadUInt16LittleEndian(Bytes.AsSpan(LayoutOffset));

    /// <summary>Gets the plaintext length without padding.</summary>
    internal long Length => BinaryPrimitives.ReadInt64LittleEndian(Bytes.AsSpan(LengthOffset));

    /// <summary>Gets the plaintext length with padding.</summary>
    internal long PaddedLength => Bytes.Length == JournalSize ? Length : Math.Max(MinimumPages, PagesFor(Length)) * ProtectedCipher.PageCapacity;

    /// <summary>Gets the exact file length.</summary>
    internal long FileLength => Bytes.Length + PaddedLength + (PagesFor(PaddedLength) * ProtectedCipher.Overhead);

    /// <summary>Recognizes an encrypted checkpoint from its first bytes.</summary>
    /// <param name="prefix">At least ten bytes.</param>
    /// <returns>Whether the file declares the encrypted major version.</returns>
    internal static bool IsProtected(ReadOnlySpan<byte> prefix) => CheckpointPageFile.IsFormat3(prefix[..CheckpointPageFile.MajorOffset])
        && BinaryPrimitives.ReadUInt16LittleEndian(prefix[CheckpointPageFile.MajorOffset..]) == MajorFormat;

    /// <summary>Creates the head of a new file with a new random salt.</summary>
    /// <param name="role">File purpose.</param>
    /// <param name="identity">Database identity.</param>
    /// <param name="generation">Checkpoint generation or journal commit.</param>
    /// <param name="length">Plaintext length.</param>
    /// <param name="layout">Plaintext checkpoint format.</param>
    /// <param name="keys">Data key and envelope.</param>
    /// <returns>Head for exactly one file.</returns>
    /// <exception cref="IOException">The content is larger than a file can hold.</exception>
    internal static ProtectedHead Create(ProtectedRole role, Guid identity, long generation, long length, CheckpointLayout layout, ProtectedKeys keys)
    {
        if (!IsSupported(length))
        {
            throw new IOException("The content exceeds the supported length of an encrypted file.");
        }

        var bytes = new byte[role == ProtectedRole.Journal ? JournalSize : CheckpointPageFile.PageSize];
        Magic(role).CopyTo(bytes);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(CheckpointPageFile.MajorOffset), MajorFormat);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CheckpointPageFile.PageSizeOffset), CheckpointPageFile.PageSize);
        _ = identity.TryWriteBytes(bytes.AsSpan(CheckpointPageFile.IdentityOffset));
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(CheckpointPageFile.GenerationOffset), generation);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(LengthOffset), length);
        _ = keys.Active.Id.TryWriteBytes(bytes.AsSpan(KeyOffset));
        RandomNumberGenerator.Fill(bytes.AsSpan(SaltOffset, SaltSize));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(RoleOffset), (ushort)role);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(RevisionOffset), Revision);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(LayoutOffset), (ushort)layout);
        if (role == ProtectedRole.Checkpoint)
        {
            keys.Envelope.CopyTo(bytes.AsSpan(JournalSize));
        }

        return Sign(bytes);
    }

    /// <summary>Validates the framing of a stored head. The pages authenticate the fields later.</summary>
    /// <param name="bytes">Complete head, owned by the result.</param>
    /// <param name="role">Expected file purpose.</param>
    /// <returns>The validated head.</returns>
    /// <exception cref="InvalidDataException">The head is damaged or has an unsupported revision.</exception>
    internal static ProtectedHead Parse(byte[] bytes, ProtectedRole role)
    {
        if (!bytes.AsSpan(0, CheckpointPageFile.MajorOffset).SequenceEqual(Magic(role)) || !CheckpointPageFile.HasDigest(bytes, FieldsSize))
        {
            throw new InvalidDataException("Damaged header of an encrypted ReactiveDB file.");
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(CheckpointPageFile.MajorOffset)) != MajorFormat
            || BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(CheckpointPageFile.PageSizeOffset)) != CheckpointPageFile.PageSize
            || BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(RevisionOffset)) != Revision)
        {
            throw new InvalidDataException("Unsupported version of an encrypted ReactiveDB file.");
        }

        var head = new ProtectedHead(bytes);
        if (BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(RoleOffset)) != (ushort)role
            || head.Generation <= 0
            || !IsSupported(head.Length)
            || bytes.AsSpan(ReservedOffset, FieldsSize - ReservedOffset).ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException("Inconsistent header of an encrypted ReactiveDB file.");
        }

        return head;
    }

    /// <summary>Replaces the envelope and keeps every field that the pages authenticate.</summary>
    /// <param name="keys">New envelope.</param>
    /// <returns>A new head for the same content.</returns>
    internal ProtectedHead WithEnvelope(ProtectedKeys keys)
    {
        var bytes = new byte[Bytes.Length];
        Fields.CopyTo(bytes);
        keys.Envelope.CopyTo(bytes.AsSpan(JournalSize));
        return Sign(bytes);
    }

    /// <summary>Checks that padded content fits in one buffer and holds more than a digest.</summary>
    /// <param name="length">Plaintext length.</param>
    /// <returns>Whether the length is supported.</returns>
    private static bool IsSupported(long length) =>
        length > SHA256.HashSizeInBytes && length <= Array.MaxLength - ((long)MinimumPages * ProtectedCipher.PageCapacity);

    /// <summary>Gets the signature of a file purpose.</summary>
    /// <param name="role">File purpose.</param>
    /// <returns>Eight signature bytes.</returns>
    private static ReadOnlySpan<byte> Magic(ProtectedRole role) => role == ProtectedRole.Journal ? "RDBRXWAL"u8 : "RDBRX003"u8;

    /// <summary>Counts the pages of a plaintext length.</summary>
    /// <param name="length">Plaintext bytes.</param>
    /// <returns>Page count.</returns>
    private static long PagesFor(long length) => (length + ProtectedCipher.PageCapacity - 1) / ProtectedCipher.PageCapacity;

    /// <summary>Adds the checksum that detects accidental damage before any key is requested.</summary>
    /// <param name="bytes">Head with a cleared checksum.</param>
    /// <returns>The completed head.</returns>
    private static ProtectedHead Sign(byte[] bytes)
    {
        _ = SHA256.HashData(bytes, bytes.AsSpan(FieldsSize));
        return new(bytes);
    }
}
