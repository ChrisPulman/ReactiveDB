// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB.Paged;

/// <summary>Alternating, checksummed commit records for an append-only column file.</summary>
/// <param name="Version">Commit generation.</param>
/// <param name="Columns">Fixed schema width.</param>
/// <param name="Count">Total records.</param>
/// <param name="End">First uncommitted page.</param>
/// <param name="LastKey">Highest committed key, ignored for empty files.</param>
internal sealed record PageManifest(long Version, int Columns, long Count, long End, long LastKey)
{
    /// <summary>Data starts after the two commit slots.</summary>
    internal const int First = 2;

    /// <summary>Maximum supported schema width.</summary>
    private const int MaximumColumns = 64;

    /// <summary>Fixed fields after the magic.</summary>
    private const int GenerationOffset = 8;

    /// <summary>Schema width field.</summary>
    private const int WidthOffset = 16;

    /// <summary>Record count field.</summary>
    private const int CountOffset = 24;

    /// <summary>Exclusive end field.</summary>
    private const int EndOffset = 32;

    /// <summary>Maximum key field.</summary>
    private const int KeyOffset = 40;

    /// <summary>Marker of the fields that earlier versions ignore.</summary>
    private const int MarkerOffset = 48;

    /// <summary>Confirmed version field.</summary>
    private const int ConfirmedOffset = 56;

    /// <summary>First page with a store identity.</summary>
    private const int TaggedOffset = 64;

    /// <summary>Store identity field.</summary>
    private const int StoreOffset = 72;

    /// <summary>Bytes of a store identity.</summary>
    private const int StoreSize = 16;

    /// <summary>Confirmed version of a slot that an earlier version wrote.</summary>
    private const long Unrecorded = -1;

    /// <summary>Start of the final page digest.</summary>
    private const int Digest = PageCache.PageSize - SHA256.HashSizeInBytes;

    /// <summary>Gets the identity in the data pages of this store, or an empty value for a file of an earlier version.</summary>
    internal Guid Store { get; init; }

    /// <summary>Gets the first page that must have the store identity.</summary>
    internal long Tagged { get; init; }

    /// <summary>Gets the newest version that a caller could have received when this slot was written, or minus one when it is not recorded.</summary>
    internal long Confirmed { get; init; } = Unrecorded;

    /// <summary>Gets the marker of a slot with a confirmed version and a store identity.</summary>
    private static ReadOnlySpan<byte> Marker => "DBRXCNF1"u8;

    /// <summary>Writes the first generation of a new store.</summary>
    /// <param name="file">Empty exclusive file.</param>
    /// <param name="columns">Requested schema.</param>
    /// <returns>Active generation.</returns>
    internal static PageManifest Create(FileStream file, int columns)
    {
        var initial = new PageManifest(0, columns, 0, First, 0) { Store = Guid.NewGuid(), Tagged = First };
        file.SetLength(First * PageCache.PageSize);
        initial.Publish(file);
        return initial;
    }

    /// <summary>Verifies a commit slot before accepting its offsets.</summary>
    /// <param name="page">Header bytes.</param>
    /// <param name="slot">Expected parity.</param>
    /// <returns>Valid header or null.</returns>
    internal static PageManifest? Decode(ReadOnlySpan<byte> page, int slot) =>
        SHA256.HashData(page[..Digest]).AsSpan().SequenceEqual(page[Digest..]) && Parse(page) is { } fields && fields.Version % First == slot
            ? fields
            : null;

    /// <summary>Reads the fields of a slot without verifying its checksum.</summary>
    /// <param name="page">Header bytes.</param>
    /// <returns>Possible header, or null when the fields are not valid.</returns>
    internal static PageManifest? Parse(ReadOnlySpan<byte> page)
    {
        var version = BinaryPrimitives.ReadInt64LittleEndian(page[GenerationOffset..]);
        var columns = BinaryPrimitives.ReadInt32LittleEndian(page[WidthOffset..]);
        var count = BinaryPrimitives.ReadInt64LittleEndian(page[CountOffset..]);
        var end = BinaryPrimitives.ReadInt64LittleEndian(page[EndOffset..]);
        if (!page.StartsWith("DBRXCOL1"u8) || version < 0 || !HasValidDimensions(columns, count, end))
        {
            return null;
        }

        var fields = new PageManifest(version, columns, count, end, BinaryPrimitives.ReadInt64LittleEndian(page[KeyOffset..]));
        return !page[MarkerOffset..].StartsWith(Marker) ? fields : fields with
        {
            Confirmed = BinaryPrimitives.ReadInt64LittleEndian(page[ConfirmedOffset..]),
            Tagged = BinaryPrimitives.ReadInt64LittleEndian(page[TaggedOffset..]),
            Store = new(page.Slice(StoreOffset, StoreSize)),
        };
    }

    /// <summary>Gives a file of an earlier version an identity for its next pages.</summary>
    /// <returns>This generation, or a copy with a new identity.</returns>
    internal PageManifest Identify() => Store == Guid.Empty ? this with { Store = Guid.NewGuid(), Tagged = End } : this;

    /// <summary>Verifies the checksum, the structure and the store of a data page.</summary>
    /// <param name="page">Bytes of the page.</param>
    /// <param name="number">Physical page.</param>
    /// <exception cref="InvalidDataException">The page is damaged or belongs to another store.</exception>
    internal void ValidatePage(ReadOnlySpan<byte> page, long number)
    {
        _ = ColumnPage.Validate(page, number, Columns);
        ValidateStore(page, number);
    }

    /// <summary>Rejects an intact page that another store wrote.</summary>
    /// <param name="page">Verified page.</param>
    /// <param name="number">Physical page.</param>
    /// <exception cref="InvalidDataException">The page has no identity or another one.</exception>
    internal void ValidateStore(ReadOnlySpan<byte> page, long number)
    {
        if (Store != Guid.Empty && number >= Tagged && ColumnPage.Store(page) != Store)
        {
            throw new InvalidDataException("The page belongs to another paged database.");
        }
    }

    /// <summary>Writes this generation to its slot and waits for the disk.</summary>
    /// <param name="file">Owning file.</param>
    internal void Publish(FileStream file)
    {
        var page = new byte[PageCache.PageSize];
        "DBRXCOL1"u8.CopyTo(page);
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(GenerationOffset), Version);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(WidthOffset), Columns);
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(CountOffset), Count);
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(EndOffset), End);
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(KeyOffset), LastKey);
        Marker.CopyTo(page.AsSpan(MarkerOffset));
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(ConfirmedOffset), Math.Max(Confirmed, Version));
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(TaggedOffset), Tagged);
        _ = Store.TryWriteBytes(page.AsSpan(StoreOffset));
        _ = SHA256.HashData(page.AsSpan(0, Digest), page.AsSpan(Digest));
        RandomAccess.Write(file.SafeFileHandle, page, (Version % First) * PageCache.PageSize);
        file.Flush(true);
    }

    /// <summary>Checks representable byte offsets and row capacity without multiplication overflow.</summary>
    /// <param name="columns">Schema width.</param>
    /// <param name="count">Stored row count.</param>
    /// <param name="end">Exclusive data boundary.</param>
    /// <returns>Whether the dimensions can describe complete nonempty data pages.</returns>
    private static bool HasValidDimensions(int columns, long count, long end)
    {
        if (columns is < 1 or > MaximumColumns || end < First || end > long.MaxValue / PageCache.PageSize || count < end - First)
        {
            return false;
        }

        var pages = end - First;
        var capacity = ColumnPage.Capacity(columns);
        var requiredPages = (count / capacity) + (count % capacity == 0 ? 0 : 1);
        return requiredPages <= pages;
    }
}
