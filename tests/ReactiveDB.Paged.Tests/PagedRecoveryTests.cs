// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using ReactiveDB.Paged;

namespace ReactiveDB.Paged.Tests;

/// <summary>Cuts a commit at each write position and damages acknowledged data.</summary>
public sealed class PagedRecoveryTests
{
    /// <summary>One page or commit slot.</summary>
    private const int Page = 16_384;

    /// <summary>Smallest unit that a disk writes as a whole.</summary>
    private const int Sector = 512;

    /// <summary>Bytes of a slot that hold its fields.</summary>
    private const int Fields = 88;

    /// <summary>Marker of the fields that earlier versions do not write.</summary>
    private const int MarkerOffset = 48;

    /// <summary>File of an earlier version with two commits.</summary>
    private const string Commits = "commits";

    /// <summary>First data page.</summary>
    private const int FirstPage = 2;

    /// <summary>Third commit.</summary>
    private const int Third = 3;

    /// <summary>A commit that stops at any write position recovers the last confirmed commit, or the complete new one.</summary>
    /// <param name="commits">Commits before the interrupted one.</param>
    /// <param name="legacy">Whether an earlier version wrote the file.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task EveryCutRecovers([Matrix(0, 1, 2, 3)] int commits, [Matrix(false, true)] bool legacy)
    {
        using var file = new StoreFile();
        await file.CommitAsync(commits);
        if (legacy)
        {
            await file.RemoveRecordsAsync();
        }

        var before = await file.ReadAsync();
        var writes = await file.RecordCommitAsync(commits);
        const int parts = 3;
        await Assert.That(writes.Count).IsEqualTo(parts);
        for (var index = 0; index < writes.Count; index++)
        {
            foreach (var (from, to) in Cuts())
            {
                var bytes = Extend(before, writes[index]);
                writes[index].Data.AsSpan(from, to - from).CopyTo(bytes.AsSpan((int)writes[index].Offset + from));
                await file.WriteAsync(bytes);
                var complete = index > 0 && from == 0 && to == Page;
                var version = await file.VersionAsync();
                await Assert.That(version == commits || version == commits + 1).IsTrue();
                await Assert.That(version > commits || (index < parts - 1 && !complete)).IsTrue();
                await file.AssertRowsAsync(version);
            }

            before = Extend(before, writes[index]);
            writes[index].Data.CopyTo(before, writes[index].Offset);
        }

        await file.WriteAsync(before);
        await Assert.That(await file.VersionAsync()).IsEqualTo(commits + 1);
    }

    /// <summary>After a cut, the next commit succeeds and is protected again.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CommitAfterCutIsConfirmed()
    {
        using var file = new StoreFile();
        await file.CommitAsync(FirstPage);
        var before = await file.ReadAsync();
        var writes = await file.RecordCommitAsync(FirstPage);
        var bytes = Extend(before, writes[0]);
        writes[0].Data.CopyTo(bytes, writes[0].Offset);
        writes[1].Data.AsSpan(0, Sector).CopyTo(bytes.AsSpan((int)writes[1].Offset));
        await file.WriteAsync(bytes);
        await file.CommitAsync(1);
        await Assert.That(await file.VersionAsync()).IsEqualTo(Third);
        await file.FlipAsync(Page);
        await file.AssertInvalidAsync();
    }

    /// <summary>Damage at any field of the newest slot is reported, and the file stays unchanged.</summary>
    /// <param name="commits">Acknowledged commits.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task DamagedNewestSlotIsReported(int commits)
    {
        using var file = new StoreFile();
        await file.CommitAsync(commits);
        var intact = await file.ReadAsync();
        var slot = commits % FirstPage * Page;
        for (var offset = 0; offset < Page; offset += offset < Fields ? 1 : Sector - 1)
        {
            await file.WriteAsync(intact);
            await file.FlipAsync(slot + offset);
            var damaged = await file.ReadAsync();
            await file.AssertInvalidAsync();
            await Assert.That(Convert.ToHexString(await file.ReadAsync())).IsEqualTo(Convert.ToHexString(damaged));
        }

        intact.AsSpan(slot, Page).Clear();
        await file.WriteAsync(intact);
        await file.AssertInvalidAsync();
    }

    /// <summary>Damage of the older slot loses no rows, so the file opens and the next commit repairs the slot.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DamagedOlderSlotKeepsAllRows()
    {
        using var file = new StoreFile();
        await file.CommitAsync(FirstPage);
        await file.FlipAsync(Page);
        await Assert.That(await file.VersionAsync()).IsEqualTo(FirstPage);
        await file.CommitAsync(1);
        await file.AssertRowsAsync(Third);
        await Assert.That(await file.VersionAsync()).IsEqualTo(Third);
    }

    /// <summary>A lost write of the newest slot is reported, because the other slot confirms the missing version.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task StaleNewestSlotIsReported()
    {
        using var file = new StoreFile();
        await file.CommitAsync(1);
        var stale = (await file.ReadAsync())[Page..(FirstPage * Page)];
        await file.CommitAsync(FirstPage);
        var bytes = await file.ReadAsync();
        stale.CopyTo(bytes, Page);
        await file.WriteAsync(bytes);
        await file.AssertInvalidAsync();
    }

    /// <summary>Empty and shortened files are reported and never become a new store.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ShortenedFilesAreReported()
    {
        using var file = new StoreFile();
        await file.CommitAsync(FirstPage);
        var bytes = await file.ReadAsync();
        int[] lengths = [0, 1, Page, (FirstPage * Page) - 1, FirstPage * Page, Third * Page, bytes.Length - 1];
        foreach (var length in lengths)
        {
            await file.WriteAsync(bytes[..length]);
            await file.AssertInvalidAsync();
            await Assert.That((await file.ReadAsync()).Length).IsEqualTo(length);
        }
    }

    /// <summary>A slot or page of another store with the same shape is reported.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ContentOfOtherStoreIsReported()
    {
        using var file = new StoreFile();
        using var other = new StoreFile();
        await file.CommitAsync(FirstPage);
        await other.CommitAsync(FirstPage);
        var own = await file.ReadAsync();
        var foreign = await other.ReadAsync();

        var slots = (byte[])own.Clone();
        foreign.AsSpan(0, Page).CopyTo(slots);
        await file.WriteAsync(slots);
        await file.AssertInvalidAsync();

        var pages = (byte[])own.Clone();
        foreign.AsSpan(FirstPage * Page, Page).CopyTo(pages.AsSpan(FirstPage * Page));
        await file.WriteAsync(pages);
        await using var database = await file.OpenAsync();
        await Assert.ThrowsAsync<InvalidDataException>(async () => await database.Current.FindAsync(0, CancellationToken.None));
        await Assert.That(await database.Current.FindAsync(1, CancellationToken.None)).IsNotNull();
    }

    /// <summary>Slots that are not consecutive commits, or that differ in shape, do not belong together.</summary>
    /// <param name="offset">Changed field of the older slot.</param>
    /// <param name="value">Valid value for the field.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(8, 5L)]
    [Arguments(16, 1L)]
    [Arguments(24, 9L)]
    [Arguments(32, 9L)]
    public async Task UnrelatedSlotsAreReported(int offset, long value)
    {
        using var file = new StoreFile();
        await file.CommitAsync(FirstPage);
        var bytes = await file.ReadAsync();
        const int end = 32;
        const int count = 24;
        const long rows = 9;
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(Page + offset), value);
        if (offset == end)
        {
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(Page + count), rows);
        }

        StoreFile.Seal(bytes.AsSpan(Page, Page));
        await file.WriteAsync(bytes);
        await file.AssertInvalidAsync();
    }

    /// <summary>In a file of an earlier version, only a commit that its pages prove is accepted from a damaged slot.</summary>
    /// <param name="offset">Damaged byte of the newest slot.</param>
    /// <param name="page">Whether a page of the commit is damaged too.</param>
    /// <param name="opens">Whether all rows are provable.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Page - 1, false, true)]
    [Arguments(Page - 1, true, false)]
    [Arguments(0, false, false)]
    [Arguments(8, false, false)]
    [Arguments(24, false, false)]
    [Arguments(25, false, false)]
    [Arguments(40, false, false)]
    public async Task EarlierVersionsNeedProof(int offset, bool page, bool opens)
    {
        using var file = new StoreFile();
        await file.CommitAsync(Third);
        await file.RemoveRecordsAsync();
        await Assert.That(await file.VersionAsync()).IsEqualTo(Third);
        await file.FlipAsync(Page + offset);
        if (page)
        {
            await file.FlipAsync(((FirstPage + FirstPage) * Page) + MarkerOffset);
        }

        if (opens)
        {
            await Assert.That(await file.VersionAsync()).IsEqualTo(Third);
            await file.AssertRowsAsync(Third);
        }
        else
        {
            await file.AssertInvalidAsync();
        }
    }

    /// <summary>In a file of an earlier version, damage in the older slot loses nothing.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EarlierVersionsKeepRowsWithoutTheOlderSlot()
    {
        using var file = new StoreFile();
        await file.CommitAsync(Third);
        await file.RemoveRecordsAsync();
        await file.FlipAsync(Page - 1);
        await Assert.That(await file.VersionAsync()).IsEqualTo(Third);
        await file.AssertRowsAsync(Third);
    }

    /// <summary>A commit of an earlier version in a new file has no record, so its damaged slot is not taken for an interrupted write.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EarlierVersionCanAppendToNewFile()
    {
        using var file = new StoreFile();
        await file.CommitAsync(FirstPage);
        var bytes = await file.ReadAsync();
        await file.CommitAsync(1);
        await file.RemoveRecordsAsync();
        var appended = await file.ReadAsync();

        // The earlier version wrote slot 1 and one page. It did not change slot 0.
        bytes.AsSpan(0, Page).CopyTo(appended);
        await file.WriteAsync(appended);
        await Assert.That(await file.VersionAsync()).IsEqualTo(Third);
        await file.FlipAsync(Page);
        await file.AssertInvalidAsync();
    }

    /// <summary>The next commit gives a file of an earlier version an identity, and its first pages stay readable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EarlierFileIsProtectedByNextCommit()
    {
        using var file = new StoreFile();
        await file.CommitAsync(1);
        await file.RemoveRecordsAsync();
        await file.CommitAsync(1);
        await file.AssertRowsAsync(FirstPage);
        await file.FlipAsync(0);
        await file.AssertInvalidAsync();
    }

    /// <summary>A file of an earlier version opens unchanged, and its rows stay after the next commit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EarlierFileOpensUnchanged()
    {
        const int rows = 6;
        using var file = StoreFile.Earlier(Commits);
        var before = await file.ReadAsync();
        await Assert.That(await file.VersionAsync()).IsEqualTo(FirstPage);
        await file.AssertRowsAsync(rows);
        await Assert.That((await file.ReadAsync()).AsSpan().SequenceEqual(before)).IsTrue();
        await file.CommitAsync(1);
        await file.AssertRowsAsync(rows + 1);
        await file.FlipAsync(Page);
        await file.AssertInvalidAsync();
    }

    /// <summary>A first commit that an earlier version cancelled or did not finish leaves pages without a slot. The store is still empty.</summary>
    /// <param name="written">Sectors of the slot that were written, from its end.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(31)]
    public async Task UnfinishedFirstCommitOfEarlierVersionOpens(int written)
    {
        using var complete = StoreFile.Earlier(Commits);
        using var file = StoreFile.Earlier("cancelled");
        var bytes = await file.ReadAsync();
        var slot = (await complete.ReadAsync()).AsSpan(((FirstPage * Page) - (written * Sector))..(FirstPage * Page));
        slot.CopyTo(bytes.AsSpan((FirstPage * Page) - slot.Length));
        await file.WriteAsync(bytes);
        await Assert.That(await file.VersionAsync()).IsEqualTo(0);
        await file.CommitAsync(1);
        await file.AssertRowsAsync(1);
    }

    /// <summary>An open that shows a complete commit without a confirmation confirms it, so later damage is not taken for an interrupted write.</summary>
    /// <param name="commits">Commits before the interrupted one.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task OpenConfirmsCompleteCommit(int commits)
    {
        using var file = new StoreFile();
        await file.CommitAsync(commits);
        var before = await file.ReadAsync();
        foreach (var write in (await file.RecordCommitAsync(commits))[..^1])
        {
            before = Extend(before, write);
            write.Data.CopyTo(before, write.Offset);
        }

        await file.WriteAsync(before);
        await Assert.That(await file.VersionAsync()).IsEqualTo(commits + 1);
        await file.FlipAsync((commits + 1) % FirstPage * Page);
        await file.AssertInvalidAsync();
    }

    /// <summary>A proven commit with a damaged slot is written again before the next commit replaces the only readable slot.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProvenSlotIsRepaired()
    {
        const int rows = 6;
        using var file = StoreFile.Earlier(Commits);
        await file.FlipAsync(Page - 1);
        var damaged = await file.ReadAsync();
        await Assert.That(await file.VersionAsync()).IsEqualTo(FirstPage);
        var repaired = await file.ReadAsync();
        foreach (var slot in (int[])[0, Page])
        {
            // The repair can stop at any sector too.
            foreach (var (from, to) in Cuts())
            {
                var bytes = (byte[])damaged.Clone();
                repaired.AsSpan(0, slot).CopyTo(bytes);
                repaired.AsSpan((slot + from)..(slot + to)).CopyTo(bytes.AsSpan(slot + from));
                await file.WriteAsync(bytes);
                await file.AssertRowsAsync(rows);
            }
        }

        // The next commit writes to the slot that was the only readable one.
        await file.WriteAsync(repaired);
        await file.CommitAsync(1);
        var next = await file.ReadAsync();
        repaired.AsSpan(0, Page).CopyTo(next);
        next.AsSpan((FirstPage * Page) - Sector, Sector).Clear();
        await file.WriteAsync(next);
        await Assert.That(await file.VersionAsync()).IsEqualTo(FirstPage);
        await file.AssertRowsAsync(rows);
    }

    /// <summary>A cancelled open changes nothing.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancelledOpenConfirmsNothing()
    {
        using var file = StoreFile.Earlier(Commits);
        await file.FlipAsync(Page - 1);
        var before = await file.ReadAsync();
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await using (var stream = new FileStream(file.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous))
        {
            await Assert.That(async () => await ManifestRecovery.OpenAsync(stream, FirstPage, stop.Token)).Throws<OperationCanceledException>();
        }

        await Assert.That((await file.ReadAsync()).AsSpan().SequenceEqual(before)).IsTrue();
    }

    /// <summary>Lists partial writes: each sector boundary, for writes that start at either end.</summary>
    /// <returns>Written ranges of one page.</returns>
    private static IEnumerable<(int From, int To)> Cuts()
    {
        for (var length = 0; length <= Page; length += Sector)
        {
            yield return (0, length);
            yield return (length, Page);
        }
    }

    /// <summary>Copies a file image with space for one write.</summary>
    /// <param name="bytes">File image.</param>
    /// <param name="write">Next write.</param>
    /// <returns>Independent image.</returns>
    private static byte[] Extend(byte[] bytes, (long Offset, byte[] Data) write)
    {
        var result = new byte[Math.Max(bytes.Length, write.Offset + write.Data.Length)];
        bytes.CopyTo(result, 0);
        return result;
    }
}
