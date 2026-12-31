// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

using static ReactiveDB.AllocatedCheckpointPage;
using static ReactiveDB.CheckpointPageFile;

namespace ReactiveDB.Tests;

/// <summary>Exercises the allocated format-3 checkpoint publication protocol.</summary>
public sealed class AllocatedCheckpointTests
{
    /// <summary>Second published sequence.</summary>
    private const int Second = 2;

    /// <summary>Third published sequence.</summary>
    private const int Third = 3;

    /// <summary>Fourth published sequence.</summary>
    private const int Fourth = 4;

    /// <summary>Fifth published sequence.</summary>
    private const int Fifth = 5;

    /// <summary>Require at least a twofold reduction in physical writes.</summary>
    private const int MinimumReduction = 2;

    /// <summary>Fixture's durable database identity.</summary>
    private static readonly Guid Identity = Guid.NewGuid();

    /// <summary>Fixture's table registration.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static row => row);

    /// <summary>Recovery schema whose row-array codec rejects the persisted data.</summary>
    private static readonly DatabaseSchema RejectingSchema = new DatabaseSchema().Register(
        Items,
        new StorageJsonContext(new() { Converters = { new RejectingArrayCodec() } }).Int32Array);

    /// <summary>Large enough to require several allocation chains, including overflow pages.</summary>
    private static readonly string LargeValue = new('x', 512 * 1024);

    /// <summary>Checks recovery, interrupted recovery, codec failure and input validation on an allocated image.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReopenAllocatedImageAcrossFailureBoundaries()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "allocated.dbrx");
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Create(Items).InsertAsync([1, Second], token), CancellationToken.None);
                await database.CheckpointFormat3Async(CancellationToken.None);
            }

            using var cancellation = new CancellationTokenSource();
            var canceling = new TableDefinition<int, int>(Items.Name, row =>
            {
                cancellation.Cancel();
                return row;
            });
            var cancelingSchema = new DatabaseSchema().Register(canceling, StorageJsonContext.Default.Int32Array);
            await Assert.That(async () => await DatabaseFile.OpenAsync(path, cancelingSchema, cancellation.Token)).Throws<OperationCanceledException>();

            await Assert.That(async () => await DatabaseFile.OpenAsync(path, RejectingSchema, CancellationToken.None)).Throws<InvalidDataException>();

            await using (var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await Assert.That(reopened.Current.Open(Items).Current.Rows[Second]).IsEqualTo(Second);
            }

            var image = await File.ReadAllBytesAsync(path);
            image[checked((int)Read(image, AllocationOffset) * PageSize)] ^= 1;
            await File.WriteAllBytesAsync(path, image);
            await Assert.That(async () => await DatabaseFile.OpenAsync(path, schema, CancellationToken.None)).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Exercises every physical write boundary, including a partial map and root write.</summary>
    /// <param name="torn">Whether to write part of the target page before interruption.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InterruptedWritesLeavePreviousCommitReadable(bool torn)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var baseline = Path.Combine(directory.FullName, "baseline.dbrx");
            var trial = Path.Combine(directory.FullName, "trial.dbrx");
            _ = await PublishAsync(baseline, 1, LargeValue);
            _ = await PublishAsync(baseline, Second, LargeValue);
            _ = await PublishAsync(baseline, Third, LargeValue);
            File.Copy(baseline, trial);
            var writes = await PublishAsync(trial, Fourth, LargeValue);
            await Assert.That(await ReadVersionAsync(trial)).IsEqualTo((long)Fourth);

            for (var index = 0; index < writes; index++)
            {
                File.Copy(baseline, trial, overwrite: true);
                var failedWrite = index;
                await Assert.That(async () => await PublishAsync(trial, Fourth, LargeValue, failedWrite, torn)).Throws<IOException>();
                await Assert.That(await ReadVersionAsync(trial)).IsEqualTo((long)Third);
                _ = await PublishAsync(trial, Fourth, LargeValue);
                await Assert.That(await ReadVersionAsync(trial)).IsEqualTo((long)Fourth);
            }

            File.Copy(baseline, trial, overwrite: true);
            await Assert.That(async () => await PublishAsync(trial, Fourth, LargeValue, writes - 1, complete: true)).Throws<IOException>();
            await Assert.That(await ReadVersionAsync(trial)).IsEqualTo((long)Fourth);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Measures physical writes, then checks that freed pages are reused after reopening.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IncrementalPublicationWritesLessAndReusesFreedPages()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "reuse.dbrx");
            _ = await PublishAsync(path, 1, LargeValue);
            var edit = LargeValue.Length / MinimumReduction;
            var changed = string.Concat(LargeValue.AsSpan(0, edit), "y", LargeValue.AsSpan(edit + 1));
            var written = await PublishAsync(path, Second, changed);
            var oldFullRewrite = CheckpointPageChain.DataPages(Image(Second, changed).Length) + (long)FirstDataPage;
            await Assert.That((long)written).IsLessThan(oldFullRewrite / MinimumReduction);

            _ = await PublishAsync(path, Third, changed);
            _ = await PublishAsync(path, Fourth, changed);
            var peak = new FileInfo(path).Length;
            _ = await PublishAsync(path, Fifth, changed);
            await Assert.That(new FileInfo(path).Length).IsEqualTo(peak);
            using var document = await JournalFiles.ReadAsync(path, CancellationToken.None);
            await Assert.That(document.RootElement[1].GetInt64()).IsEqualTo((long)Fifth);
            await Assert.That(document.RootElement[Third][Second][0].GetString()![edit]).IsEqualTo('y');
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Accounts for map self-allocation and enforces the supported file size.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AllocatorExpandsItsMapAndEnforcesItsPhysicalLimit()
    {
        var states = new byte[Capacity];
        Array.Fill(states, (byte)1);
        var allocator = new AllocatedCheckpoint.Allocation(states);
        await Assert.That(allocator.ReserveMap().Count).IsEqualTo(Second);
        await Assert.That(allocator.Length).IsEqualTo(Capacity + Second);

        var full = new byte[(Array.MaxLength / PageSize) - (int)FirstDataPage];
        Array.Fill(full, (byte)1);
        var fullAllocator = new AllocatedCheckpoint.Allocation(full);
        await Assert.That(() => fullAllocator.Take()).Throws<IOException>();
    }

    /// <summary>Verifies that a torn published slot can replay its WAL from the retained root.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TornLatestRootRecoversThroughRetainedWal()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "wal.dbrx");
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Create(Items).InsertAsync([1], token), CancellationToken.None);
                await database.CheckpointFormat3Async(CancellationToken.None);
                _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Open(Items).InsertAsync([Second], token), CancellationToken.None);
                await database.CheckpointFormat3Async(CancellationToken.None);
                _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Open(Items).InsertAsync([Third], token), CancellationToken.None);
                await database.CheckpointFormat3Async(CancellationToken.None);
            }

            var bytes = await File.ReadAllBytesAsync(path);
            bytes[SuperblockDigestOffset] ^= 1;
            await File.WriteAllBytesAsync(path, bytes);
            var recovered = await DatabaseIntegrity.CheckAsync(path, schema, CancellationToken.None);
            await Assert.That(recovered.Version).IsEqualTo((long)Third);
            await Assert.That(recovered.Open(Items).Current.Rows.Count).IsEqualTo(Third);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Rejects allocation inconsistencies even with valid checksums.</summary>
    /// <param name="fault">Which reachable metadata or data field to damage.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("untracked")]
    [Arguments("duplicate")]
    [Arguments("checksum")]
    [Arguments("kind")]
    [Arguments("length")]
    [Arguments("short-chain")]
    [Arguments("stale")]
    [Arguments("creation")]
    [Arguments("incarnation")]
    [Arguments("owner")]
    [Arguments("physical-id")]
    [Arguments("out-of-range")]
    [Arguments("decoded-size")]
    [Arguments("short-map")]
    [Arguments("partial-entry")]
    public async Task IntegrityRejectsCorruptReachablePages(string fault)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "integrity.dbrx");
        try
        {
            _ = await PublishAsync(path, 1, "row");
            var bytes = await File.ReadAllBytesAsync(path);
            DamageAllocation(bytes, fault);
            await File.WriteAllBytesAsync(path, bytes);
            await Assert.That(async () => await ReadVersionAsync(path)).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Rejects a checksum-valid but inconsistent generation pair.</summary>
    /// <param name="fault">Which predecessor relationship to invalidate.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("profile")]
    [Arguments("identity")]
    [Arguments("generation")]
    [Arguments("sequence")]
    [Arguments("declared-count")]
    [Arguments("unprotected")]
    [Arguments("phantom-retired")]
    [Arguments("missing-map")]
    [Arguments("out-of-range-map")]
    [Arguments("truncated")]
    public async Task IntegrityRejectsInconsistentPredecessorAndRoots(string fault)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "roots.dbrx");
        try
        {
            _ = await PublishAsync(path, 1, "row");
            _ = await PublishAsync(path, Second, "row");
            _ = await PublishAsync(path, Third, "row");
            var bytes = await File.ReadAllBytesAsync(path);
            await File.WriteAllBytesAsync(path, DamageRoots(bytes, fault));
            await Assert.That(async () => await ReadVersionAsync(path)).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Reads the image profile, refuses a partial image file, and converts only when requested.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExplicitCheckpointUpgradesImageProfileAndAnUnchangedCommitDoesNotFlip()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "image.dbrx");
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            var json = Encoding.UTF8.GetBytes($"[\"ReactiveDB/Checkpoint2\",1,\"{Identity:D}\",[\"items\",1,[1]]]");
            await CheckpointPageFile.WriteAsync(path, json, 1, Identity, Identity, CancellationToken.None);
            var image = await File.ReadAllBytesAsync(path);
            await File.WriteAllBytesAsync(path, [.. image, 0]);
            await Assert.That(async () => await ReadVersionAsync(path)).Throws<InvalidDataException>();
            await File.WriteAllBytesAsync(path, image);

            await using var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(database.Current.Open(Items).Current.Rows.Count).IsEqualTo(1);
            await database.CheckpointFormat3Async(CancellationToken.None);
            var allocated = await File.ReadAllBytesAsync(path);
            await Assert.That(IsAllocated(allocated)).IsTrue();
            await database.CheckpointFormat3Async(CancellationToken.None);
            var unchanged = await File.ReadAllBytesAsync(path);
            await Assert.That(unchanged.AsSpan().SequenceEqual(allocated)).IsTrue();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Alters allocation consistency without damaging the physical digest.</summary>
    /// <param name="bytes">Complete checkpoint file.</param>
    /// <param name="fault">Field to damage.</param>
    private static void DamageAllocation(byte[] bytes, string fault)
    {
        const int payloadVersion = sizeof(ushort);
        const int recordSize = 3 * sizeof(ulong);
        const int lengthOffset = recordSize - sizeof(ulong);
        var root = Read(bytes, fault is "untracked" or "short-map" ? AllocationOffset : CatalogOffset);
        var page = bytes.AsMemory((int)root * PageSize, PageSize);
        var body = page.Span[(CheckpointPageChain.HeaderSize + payloadVersion)..];
        switch (fault)
        {
            case "duplicate":
            {
                body[..recordSize].CopyTo(body[recordSize..]);
                break;
            }

            case "untracked":
            {
                body[0] = 0;
                break;
            }

            case "checksum":
            {
                page.Span[CheckpointPageChain.PageDigestOffset] ^= 1;
                return;
            }

            case "kind":
            {
                page.Span[CheckpointPageChain.KindOffset] = byte.MaxValue;
                break;
            }

            case "length":
            {
                page.Span[CheckpointPageChain.EncodedOffset] ^= 1;
                break;
            }

            case "short-chain":
            {
                page.Span[CheckpointPageChain.NextOffset] = 0;
                break;
            }

            case "stale":
            {
                body[sizeof(ulong)] = 0;
                break;
            }

            case "out-of-range":
            {
                body[0] = byte.MaxValue;
                break;
            }

            default:
            {
                DamagePageGeometry(page.Span, fault, lengthOffset);
                break;
            }
        }

        SignDataPage(page.Span);
    }

    /// <summary>Alters decoded size or identity while preserving the other page fields.</summary>
    /// <param name="page">Physical page.</param>
    /// <param name="fault">Field to modify.</param>
    /// <param name="lengthOffset">Catalog record length offset.</param>
    private static void DamagePageGeometry(Span<byte> page, string fault, int lengthOffset)
    {
        if (fault is "short-map" or "partial-entry")
        {
            var length = page[CheckpointPageChain.EncodedOffset];
            page[CheckpointPageChain.HeaderSize + length - 1] = 0;
            page[CheckpointPageChain.EncodedOffset]--;
            page[CheckpointPageChain.DecodedOffset]--;
            return;
        }

        var offset = fault switch
        {
            "physical-id" => CheckpointPageChain.PageIdOffset,
            "creation" => CheckpointPageChain.CreatedOffset,
            "owner" => CheckpointPageChain.OwnerOffset,
            "incarnation" => CheckpointPageChain.IncarnationOffset,
            _ => CheckpointPageChain.HeaderSize + sizeof(ushort) + lengthOffset,
        };
        page[offset]++;
    }

    /// <summary>Damages an allocated file's root relationship while retaining valid page digests.</summary>
    /// <param name="bytes">File containing generations two and three.</param>
    /// <param name="fault">Fixture mutation.</param>
    /// <returns>Mutated file bytes.</returns>
    private static byte[] DamageRoots(byte[] bytes, string fault)
    {
        var active = bytes[..PageSize];
        var prior = bytes[PageSize..(Second * PageSize)];
        var count = Read(active, PageCountOffset);
        switch (fault)
        {
            case "profile":
            {
                EncodeSuperblock(prior, new(Second, Identity, Identity, Second, 1), count, FirstDataPage, NullReference);
                break;
            }

            case "identity":
            {
                prior[IdentityOffset] ^= 1;
                break;
            }

            case "generation":
            {
                Write(prior, GenerationOffset, 1);
                break;
            }

            case "sequence":
            {
                Write(prior, SequenceOffset, Fourth);
                Write(prior, WalBoundaryOffset, Fourth);
                break;
            }

            case "declared-count":
            {
                Array.Resize(ref bytes, bytes.Length + PageSize);
                Write(prior, PageCountOffset, count + 1);
                break;
            }

            case "unprotected" or "phantom-retired":
            {
                return DamageRetirement(bytes, active, fault == "unprotected");
            }

            default:
            {
                return DamageGeometry(bytes, active, fault);
            }
        }

        SignSlot(prior);
        prior.CopyTo(bytes, PageSize);
        return bytes;
    }

    /// <summary>Changes active allocation states without changing live-page reachability.</summary>
    /// <param name="bytes">Checkpoint file.</param>
    /// <param name="active">Active superblock.</param>
    /// <param name="unprotected">Whether to free a protected page rather than invent a retired page.</param>
    /// <returns>Mutated file bytes.</returns>
    private static byte[] DamageRetirement(byte[] bytes, byte[] active, bool unprotected)
    {
        const byte free = 0;
        const byte retired = 2;
        var root = Read(active, AllocationOffset);
        var count = (int)(Read(active, PageCountOffset) - FirstDataPage);
        var page = bytes.AsSpan((int)root * PageSize, PageSize);
        var entries = page.Slice(CheckpointPageChain.HeaderSize + sizeof(ushort), count);
        entries[entries.IndexOf(unprotected ? retired : free)] = unprotected ? free : retired;
        SignDataPage(page);
        return bytes;
    }

    /// <summary>Mutates the active root geometry.</summary>
    /// <param name="bytes">Checkpoint file.</param>
    /// <param name="active">Active superblock.</param>
    /// <param name="fault">Which root field is invalid.</param>
    /// <returns>Mutated file bytes.</returns>
    private static byte[] DamageGeometry(byte[] bytes, byte[] active, string fault)
    {
        var count = Read(active, PageCountOffset);
        if (fault == "truncated")
        {
            Write(active, PageCountOffset, count + 1);
        }
        else
        {
            Write(active, AllocationOffset, fault == "missing-map" ? 0 : count);
        }

        SignSlot(active);
        active.CopyTo(bytes, 0);
        return bytes;
    }

    /// <summary>Re-signs a fixture superblock after mutation.</summary>
    /// <param name="slot">Entire superblock.</param>
    private static void SignSlot(byte[] slot)
    {
        var checksum = slot.AsSpan(SuperblockDigestOffset, SHA256.HashSizeInBytes);
        checksum.Clear();
        _ = SHA256.HashData(slot, checksum);
    }

    /// <summary>Updates the digested data page without changing other fields.</summary>
    /// <param name="page">Physical page.</param>
    private static void SignDataPage(Span<byte> page)
    {
        var checksum = page.Slice(CheckpointPageChain.PageDigestOffset, SHA256.HashSizeInBytes);
        checksum.Clear();
        _ = SHA256.HashData(page, checksum);
    }

    /// <summary>Builds a checkpoint image with a large independent data entry.</summary>
    /// <param name="version">Fixture version.</param>
    /// <param name="value">Fixture payload.</param>
    /// <returns>UTF-8 checkpoint image.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte[] Image(long version, string value) =>
        Encoding.UTF8.GetBytes($"[\"ReactiveDB/Checkpoint2\",{version},\"{Identity:D}\",[\"items\",1,[\"{value}\"]]]");

    /// <summary>Publishes a fixture generation with an optional interrupted write.</summary>
    /// <param name="path">Fixture file.</param>
    /// <param name="version">New sequence and generation.</param>
    /// <param name="value">Fixture data.</param>
    /// <param name="failAt">Write to interrupt, or minus one.</param>
    /// <param name="torn">Whether to write an incomplete page before failing.</param>
    /// <param name="complete">Whether to write the entire page before failing.</param>
    /// <returns>Number of physical writes.</returns>
    private static async Task<int> PublishAsync(string path, long version, string value, int failAt = -1, bool torn = false, bool complete = false)
    {
        await using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous | FileOptions.WriteThrough);
        AllocatedCheckpoint? previous = null;
        var slot = 0;
        if (stream.Length != 0)
        {
            var roots = await ReadRootsAsync(stream, CancellationToken.None);
            previous = await AllocatedCheckpoint.ReadAsync(stream, roots.Active, roots.Prior, CancellationToken.None, forPublication: true);
            slot = 1 - roots.Slot;
        }

        var count = 0;
        await AllocatedCheckpoint.PublishAsync(stream, Image(version, value), new(version, Identity, Identity, (ulong)version, slot), previous, CancellationToken.None, WritePageAsync);
        return count;

        async ValueTask WritePageAsync(FileStream file, ReadOnlyMemory<byte> page, CancellationToken token)
        {
            if (count == failAt)
            {
                if (complete || torn)
                {
                    await file.WriteAsync(complete ? page : page[..SuperblockDigestOffset], token);
                }

                throw new IOException("Injected interruption.");
            }

            count++;
            await file.WriteAsync(page, token);
        }
    }

    /// <summary>Reads the checkpoint version without using the WAL.</summary>
    /// <param name="path">Fixture file.</param>
    /// <returns>Selected checkpoint version.</returns>
    private static async Task<long> ReadVersionAsync(string path)
    {
        using var document = await JournalFiles.ReadAsync(path, CancellationToken.None);
        return document.RootElement[1].GetInt64();
    }

    /// <summary>Fails when recovery invokes the registered row-array codec.</summary>
    private sealed class RejectingArrayCodec : JsonConverter<int[]>
    {
        /// <inheritdoc/>
        public override int[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new JsonException("Test codec rejected the recovered row array.");

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, int[] value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
