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

    /// <summary>Start of the final page digest.</summary>
    private const int Digest = PageCache.PageSize - SHA256.HashSizeInBytes;

    /// <summary>Initializes a new file or selects the newest intact commit.</summary>
    /// <param name="file">Exclusive file.</param>
    /// <param name="columns">Requested schema.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>Active generation.</returns>
    /// <exception cref="InvalidDataException">Missing manifest, wrong schema or truncated pages.</exception>
    internal static async Task<PageManifest> OpenAsync(FileStream file, int columns, CancellationToken token)
    {
        const int headers = First * PageCache.PageSize;
        if (file.Length == 0)
        {
            var initial = new PageManifest(0, columns, 0, First, 0);
            file.SetLength(headers);
            initial.Publish(file);
            return initial;
        }

        if (file.Length < headers)
        {
            throw new InvalidDataException("Incomplete paged database header.");
        }

        var buffer = new byte[headers];
        await file.ReadExactlyAsync(buffer, token).ConfigureAwait(false);
        var left = Decode(buffer.AsSpan(0, PageCache.PageSize), 0);
        var right = Decode(buffer.AsSpan(PageCache.PageSize), 1);
        var current = right is not null && (left is null || right.Version > left.Version) ? right : left;
        if (current is null || current.Columns != columns || current.End > file.Length / PageCache.PageSize)
        {
            throw new InvalidDataException("Wrong file profile, mismatched column count or damaged paged database.");
        }

        return current;
    }

    /// <summary>Publishes the new root only after all data has reached disk.</summary>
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
        _ = SHA256.HashData(page.AsSpan(0, Digest), page.AsSpan(Digest));
        RandomAccess.Write(file.SafeFileHandle, page, (Version % First) * PageCache.PageSize);
        file.Flush(true);
    }

    /// <summary>Verifies a commit slot before accepting its offsets.</summary>
    /// <param name="page">Header bytes.</param>
    /// <param name="slot">Expected parity.</param>
    /// <returns>Valid header or null.</returns>
    private static PageManifest? Decode(ReadOnlySpan<byte> page, int slot)
    {
        if (!page.StartsWith("DBRXCOL1"u8) || !SHA256.HashData(page[..Digest]).AsSpan().SequenceEqual(page[Digest..]))
        {
            return null;
        }

        var version = BinaryPrimitives.ReadInt64LittleEndian(page[GenerationOffset..]);
        var columns = BinaryPrimitives.ReadInt32LittleEndian(page[WidthOffset..]);
        var count = BinaryPrimitives.ReadInt64LittleEndian(page[CountOffset..]);
        var end = BinaryPrimitives.ReadInt64LittleEndian(page[EndOffset..]);
        var key = BinaryPrimitives.ReadInt64LittleEndian(page[KeyOffset..]);
        return version < 0 || version % First != slot || !HasValidDimensions(columns, count, end)
            ? null
            : new(version, columns, count, end, key);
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
