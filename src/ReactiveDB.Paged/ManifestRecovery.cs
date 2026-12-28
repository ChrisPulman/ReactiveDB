// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Paged;

/// <summary>Selects the last confirmed commit and tells an interrupted write from damage.</summary>
/// <remarks>
/// A commit writes its own slot, then records its version as confirmed in the other slot, and only then returns to the caller. When the newer
/// slot is unreadable, the older slot therefore shows whether a caller received that commit. Files of earlier versions have no such record.
/// For them, only a slot that is provably interrupted or a commit that is provably complete is accepted. A commit that an open accepts without
/// a confirmation becomes visible to the caller, so the open confirms it first.
/// </remarks>
internal static class ManifestRecovery
{
    /// <summary>Smallest unit that a disk writes as a whole. It holds all fields of a slot.</summary>
    private const int Sector = 512;

    /// <summary>Reads both commit slots.</summary>
    /// <param name="file">Exclusive file.</param>
    /// <param name="columns">Requested schema.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>Last confirmed generation, or a later one whose write is complete.</returns>
    /// <exception cref="InvalidDataException">The file is not a paged database, is damaged or lost acknowledged data.</exception>
    internal static async Task<PageManifest> OpenAsync(FileStream file, int columns, CancellationToken token)
    {
        const int headers = PageManifest.First * PageCache.PageSize;
        if (file.Length < headers)
        {
            throw new InvalidDataException("Incomplete paged database header.");
        }

        var buffer = new byte[headers];
        file.Position = 0;
        await file.ReadExactlyAsync(buffer, token).ConfigureAwait(false);
        var (older, current, damaged) = await SelectAsync(file, buffer, token).ConfigureAwait(false);
        if (current.Columns != columns || current.End > file.Length / PageCache.PageSize)
        {
            throw Damaged();
        }

        token.ThrowIfCancellationRequested();
        Confirm(file, older, current, damaged);
        return current;
    }

    /// <summary>Selects the active generation from both slots.</summary>
    /// <param name="file">Exclusive file.</param>
    /// <param name="slots">Bytes of both slots.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>Previous and active generation, and whether one slot is unreadable. Both are the same when no later commit is complete.</returns>
    private static async Task<(PageManifest Older, PageManifest Current, bool Damaged)> SelectAsync(FileStream file, ReadOnlyMemory<byte> slots, CancellationToken token)
    {
        var left = PageManifest.Decode(slots.Span[..PageCache.PageSize], 0);
        var right = PageManifest.Decode(slots.Span[PageCache.PageSize..], 1);
        if (left is not null && right is not null)
        {
            var (older, newer) = Order(left, right);
            return (older, newer, false);
        }

        var valid = left ?? right ?? throw Damaged();
        var other = slots.Slice(left is null ? 0 : PageCache.PageSize, PageCache.PageSize);
        return valid.Confirmed > valid.Version ? throw Lost() : (valid, await ResolveAsync(file, valid, other, token).ConfigureAwait(false), true);
    }

    /// <summary>Makes a commit durable that no caller received yet, because this open shows it to the caller.</summary>
    /// <param name="file">Exclusive file.</param>
    /// <param name="older">Previous generation, or the active one when no later commit is complete.</param>
    /// <param name="current">Active generation.</param>
    /// <param name="damaged">Whether the slot of a later generation has an invalid checksum.</param>
    private static void Confirm(FileStream file, PageManifest older, PageManifest current, bool damaged)
    {
        // An earlier version left no record. Its file stays unchanged until the next commit, unless a slot needs a repair.
        if (older.Confirmed >= current.Version || older.Version == current.Version || (!damaged && current.Store == Guid.Empty))
        {
            return;
        }

        // A terminated process can leave its last writes only in the memory of the operating system.
        file.Flush(true);
        if (damaged)
        {
            // The next commit overwrites the readable slot. An interruption would then leave two unreadable slots.
            current.Publish(file);
        }

        (older with { Confirmed = current.Version }).Publish(file);
    }

    /// <summary>Checks that both slots are consecutive commits of one store.</summary>
    /// <param name="left">Even generation.</param>
    /// <param name="right">Odd generation.</param>
    /// <returns>Both generations in commit order.</returns>
    /// <exception cref="InvalidDataException">The slots do not belong together, or a confirmed commit is missing.</exception>
    private static (PageManifest Older, PageManifest Newer) Order(PageManifest left, PageManifest right)
    {
        var (older, newer) = left.Version < right.Version ? (left, right) : (right, left);
        if (newer.Confirmed > newer.Version)
        {
            throw Lost();
        }

        var foreign = older.Store != Guid.Empty && newer.Store != Guid.Empty && older.Store != newer.Store;
        return !foreign && Precedes(older, newer) ? (older, newer) : throw Damaged();
    }

    /// <summary>Decides between an interrupted write and damage when one slot is unreadable.</summary>
    /// <param name="file">Exclusive file.</param>
    /// <param name="valid">Readable slot, which confirms no later commit.</param>
    /// <param name="other">Bytes of the unreadable slot.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>Last confirmed or complete generation.</returns>
    private static async Task<PageManifest> ResolveAsync(FileStream file, PageManifest valid, ReadOnlyMemory<byte> other, CancellationToken token)
    {
        // The first sector of a written slot is never empty. The first commit of an empty store was therefore interrupted or cancelled, also
        // when an earlier version left its pages behind.
        if (valid.Version == 0 && !other.Span[..Sector].ContainsAnyExcept((byte)0))
        {
            return valid;
        }

        // This version tags its pages and records an acknowledged commit in the readable slot. A tagged page after that slot is therefore
        // part of an interrupted commit. An earlier version writes neither, so its page needs further proof.
        var staged = await StagedAsync(file, valid.End, valid.Columns, token).ConfigureAwait(false);
        var interrupted = staged is null
            ? valid.Confirmed == valid.Version
            : ColumnPage.Store(staged) != Guid.Empty;
        return interrupted ? valid : await InspectAsync(file, valid, other, token).ConfigureAwait(false);
    }

    /// <summary>Decides from the fields of an unreadable slot, without a record of the confirmed version.</summary>
    /// <param name="file">Exclusive file.</param>
    /// <param name="valid">Readable slot.</param>
    /// <param name="other">Bytes of the unreadable slot.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>Last confirmed or complete generation.</returns>
    /// <exception cref="InvalidDataException">The unreadable slot could hold an acknowledged commit.</exception>
    private static async Task<PageManifest> InspectAsync(FileStream file, PageManifest valid, ReadOnlyMemory<byte> other, CancellationToken token)
    {
        // Disks write whole sectors, and all fields are in the first one. An interrupted write leaves either the old or the new fields there.
        if (PageManifest.Parse(other.Span) is not { } fields)
        {
            throw Lost();
        }

        if (Precedes(fields, valid))
        {
            return valid;
        }

        return Precedes(valid, fields) && await IsCompleteAsync(file, valid, fields, token).ConfigureAwait(false) ? fields : throw Lost();
    }

    /// <summary>Compares two generations. Every commit adds at least one page and one row.</summary>
    /// <param name="older">Earlier generation.</param>
    /// <param name="newer">Later generation.</param>
    /// <returns>Whether the later generation can directly follow the earlier one.</returns>
    private static bool Precedes(PageManifest older, PageManifest newer) =>
        newer.Version - older.Version == 1 && older.Columns == newer.Columns && older.End < newer.End && older.Count < newer.Count;

    /// <summary>Verifies every page that a commit added.</summary>
    /// <param name="file">Exclusive file.</param>
    /// <param name="before">Previous generation.</param>
    /// <param name="after">Commit whose slot has an invalid checksum.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>Whether the pages contain exactly the rows of the commit.</returns>
    private static async Task<bool> IsCompleteAsync(FileStream file, PageManifest before, PageManifest after, CancellationToken token)
    {
        var count = before.Count;
        var last = before.LastKey;
        for (var number = before.End; number < after.End; number++)
        {
            if (await StagedAsync(file, number, before.Columns, token).ConfigureAwait(false) is not { } page)
            {
                return false;
            }

            var keys = ColumnPage.Values(page, 0);
            count += keys.Length;
            last = keys[^1];
        }

        return count == after.Count && last == after.LastKey;
    }

    /// <summary>Reads a page that no readable slot confirms.</summary>
    /// <param name="file">Exclusive file.</param>
    /// <param name="number">Physical page.</param>
    /// <param name="columns">Schema width.</param>
    /// <param name="token">Open cancellation.</param>
    /// <returns>Valid page, or null.</returns>
    private static async Task<byte[]?> StagedAsync(FileStream file, long number, int columns, CancellationToken token)
    {
        if (number >= file.Length / PageCache.PageSize)
        {
            return null;
        }

        var page = new byte[PageCache.PageSize];
        file.Position = number * PageCache.PageSize;
        await file.ReadExactlyAsync(page, token).ConfigureAwait(false);
        try
        {
            _ = ColumnPage.Validate(page, number, columns);
            return page;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Creates the failure for a file that cannot be read as this store.</summary>
    /// <returns>The failure to throw.</returns>
    private static InvalidDataException Damaged() => new("Wrong file profile, mismatched column count or damaged paged database.");

    /// <summary>Creates the failure for a commit that a caller may have received.</summary>
    /// <returns>The failure to throw.</returns>
    private static InvalidDataException Lost() =>
        new("The newest commit record of the paged database is damaged, and acknowledged rows would be lost. The file is unchanged. Restore it from a copy.");
}
