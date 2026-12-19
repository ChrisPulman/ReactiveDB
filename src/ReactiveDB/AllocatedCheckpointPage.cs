// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

using static ReactiveDB.CheckpointPageChain;
using static ReactiveDB.CheckpointPageFile;

namespace ReactiveDB;

/// <summary>Physical framing shared by allocated checkpoint page chains.</summary>
internal static class AllocatedCheckpointPage
{
    /// <summary>Catalog directory.</summary>
    internal const ushort CatalogKind = 1;

    /// <summary>Table data fragment.</summary>
    internal const ushort DataKind = 2;

    /// <summary>Continuation of a data fragment.</summary>
    internal const ushort OverflowKind = 4;

    /// <summary>Allocation state bytes.</summary>
    internal const ushort MapKind = 6;

    /// <summary>Usable bytes after the payload version.</summary>
    internal const int Capacity = PayloadCapacity - VersionSize;

    /// <summary>Payload version field length.</summary>
    private const int VersionSize = sizeof(ushort);

    /// <summary>Physical pages needed for a nonempty record.</summary>
    /// <param name="length">Record byte length.</param>
    /// <returns>Page count.</returns>
    internal static int Count(int length) => 1 + ((length - 1) / Capacity);

    /// <summary>Reads an unsigned field from a page.</summary>
    /// <param name="page">Physical page.</param>
    /// <param name="offset">Field offset.</param>
    /// <returns>Field value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong Read(byte[] page, int offset) => BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(offset));

    /// <summary>Writes an unsigned field to a page.</summary>
    /// <param name="page">Physical page.</param>
    /// <param name="offset">Field offset.</param>
    /// <param name="value">Field value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Write(byte[] page, int offset, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(offset), value);

    /// <summary>Encodes one physical page with its initialized header and checksum.</summary>
    /// <param name="page">Reusable destination buffer.</param>
    /// <param name="kind">Page kind.</param>
    /// <param name="id">Physical identifier.</param>
    /// <param name="generation">Creation generation and allocation incarnation.</param>
    /// <param name="owner">First page of the chain.</param>
    /// <param name="next">Next page or null reference.</param>
    /// <param name="body">Page payload following its version.</param>
    internal static void Encode(byte[] page, ushort kind, ulong id, ulong generation, ulong owner, ulong next, ReadOnlySpan<byte> body)
    {
        Array.Clear(page);
        "RDBXP003"u8.CopyTo(page);
        BinaryPrimitives.WriteUInt16LittleEndian(page.AsSpan(KindOffset), kind);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(HeaderSizeOffset), HeaderSize);
        Write(page, PageIdOffset, id);
        Write(page, IncarnationOffset, generation);
        Write(page, CreatedOffset, generation);
        Write(page, OwnerOffset, owner);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(EncodedOffset), body.Length + VersionSize);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(DecodedOffset), body.Length + VersionSize);
        Write(page, NextOffset, next);
        BinaryPrimitives.WriteUInt16LittleEndian(page.AsSpan(HeaderSize), 1);
        body.CopyTo(page.AsSpan(HeaderSize + VersionSize));
        _ = SHA256.HashData(page, page.AsSpan(PageDigestOffset, SHA256.HashSizeInBytes));
    }

    /// <summary>Validates an entire page before exposing any payload bytes.</summary>
    /// <param name="page">Physical page.</param>
    /// <param name="kind">Expected page kind.</param>
    /// <param name="id">Expected physical identifier.</param>
    /// <param name="generation">Expected generation and incarnation.</param>
    /// <param name="owner">Expected chain root.</param>
    /// <returns>Verified body bytes.</returns>
    internal static ReadOnlyMemory<byte> Decode(byte[] page, ushort kind, ulong id, ulong generation, ulong owner)
    {
        if (!HasDigest(page, PageDigestOffset))
        {
            throw Corrupt(id, generation, "checksum mismatch");
        }

        if (!HasFraming(page, kind) || !HasIdentity(page, id, generation, owner))
        {
            throw Corrupt(id, generation, "invalid header, incarnation, owner or page kind");
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(EncodedOffset));
        if (length is <= VersionSize or > PayloadCapacity
            || BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(DecodedOffset)) != length
            || page.AsSpan(HeaderSize + length).ContainsAnyExcept((byte)0))
        {
            throw Corrupt(id, generation, "invalid payload length or padding");
        }

        return page.AsMemory(HeaderSize + VersionSize, length - VersionSize);
    }

    /// <summary>Identifies a corrupt page and the generation that should own it.</summary>
    /// <param name="id">Page identifier.</param>
    /// <param name="generation">Expected generation.</param>
    /// <param name="reason">Validation error.</param>
    /// <returns>Format-specific integrity exception.</returns>
    internal static InvalidDataException Corrupt(ulong id, ulong generation, string reason) =>
        new($"Invalid RDBRX003 page {id} (generation {generation}): {reason}.");

    /// <summary>Validates the common immutable header fields.</summary>
    /// <param name="page">Physical page.</param>
    /// <param name="kind">Expected kind.</param>
    /// <returns>Whether magic, kind, flags and header size match.</returns>
    private static bool HasFraming(byte[] page, ushort kind) => page.AsSpan(0, KindOffset).SequenceEqual("RDBXP003"u8)
        && BinaryPrimitives.ReadUInt16LittleEndian(page.AsSpan(KindOffset)) == kind
        && BinaryPrimitives.ReadUInt16LittleEndian(page.AsSpan(FlagsOffset)) == 0
        && BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(HeaderSizeOffset)) == HeaderSize
        && BinaryPrimitives.ReadUInt16LittleEndian(page.AsSpan(HeaderSize)) == 1;

    /// <summary>Verifies the page's physical address and chain identity.</summary>
    /// <param name="page">Physical page.</param>
    /// <param name="id">Expected physical identifier.</param>
    /// <param name="generation">Expected generation and incarnation.</param>
    /// <param name="owner">Expected chain root.</param>
    /// <returns>Whether the identity matches.</returns>
    private static bool HasIdentity(byte[] page, ulong id, ulong generation, ulong owner) =>
        Read(page, PageIdOffset) == id && Read(page, IncarnationOffset) == generation && Read(page, CreatedOffset) == generation && Read(page, OwnerOffset) == owner;
}
