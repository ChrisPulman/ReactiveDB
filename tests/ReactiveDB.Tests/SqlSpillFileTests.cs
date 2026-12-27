// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks bounded spill encoding, corruption detection and file ownership.</summary>
public sealed class SqlSpillFileTests
{
    /// <summary>Working memory and disk allowance.</summary>
    private const long ResourceBudget = 1024;

    /// <summary>Bounded test block size.</summary>
    private const int MaximumBlockBytes = 16;

    /// <summary>Encoded size of two test blocks.</summary>
    private const long RoundTripBytes = 43;

    /// <summary>Quota allowing exactly one three-byte block.</summary>
    private const long QuotaBytes = 35;

    /// <summary>Encoded file header size.</summary>
    private const long HeaderBytes = 24;

    /// <summary>Partial encoded block header length.</summary>
    private const long TruncatedBytes = 25;

    /// <summary>Flips all bits in a corrupted byte.</summary>
    private const int CorruptionMask = 255;

    /// <summary>Three-byte block used for round trips and framing faults.</summary>
    private static readonly byte[] Block = [1, 2, 3];

    /// <summary>Round trips independent blocks and releases ownership exactly once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BlocksRoundTripAndDisposeDeletesFile()
    {
        using var resources = new SqlQueryResources(ResourceBudget, ResourceBudget);
        var file = new SqlSpillFile(resources, MaximumBlockBytes);
        var path = file.Path;
        file.WriteBlock(Block);
        file.WriteBlock([]);
        file.Rewind();
        await Assert.That(file.ReadBlock()!.AsSpan().SequenceEqual(Block)).IsTrue();
        await Assert.That(file.ReadBlock()!.Length).IsEqualTo(0);
        await Assert.That(file.ReadBlock()).IsNull();
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(RoundTripBytes);
        file.Dispose();
        file.Dispose();
        await Assert.That(File.Exists(path)).IsFalse();
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(resources.OwnedSpillFileCount).IsEqualTo(0);
        await Assert.That(Directory.Exists(resources.SpillDirectory)).IsFalse();
        await Assert.That(resources.CleanupFailures).IsEmpty();
    }

    /// <summary>Disk reservations reject a write before any bytes reach the file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotaAndEncodingBoundsPrecedeWrites()
    {
        using var resources = new SqlQueryResources(ResourceBudget, QuotaBytes);
        using var file = new SqlSpillFile(resources, sizeof(int));
        file.WriteBlock(Block);
        await Assert.That(() => file.WriteBlock([1])).Throws<InvalidOperationException>();
        await Assert.That(() => file.WriteBlock(new byte[sizeof(int) + 1])).Throws<InvalidOperationException>();
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(QuotaBytes);
        await Assert.That(resources.SpillBytesWritten).IsEqualTo(QuotaBytes);
        file.Rewind();
        await Assert.That(file.ReadBlock()!.Length).IsEqualTo(Block.Length);
        await Assert.That(file.ReadBlock()).IsNull();
    }

    /// <summary>Disposing a query closes handles before deleting owned temporary files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QueryDisposalClosesOwnedFiles()
    {
        var resources = new SqlQueryResources(ResourceBudget, ResourceBudget);
        using var file = new SqlSpillFile(resources, MaximumBlockBytes);
        file.WriteBlock(Block);
        resources.Dispose();
        await Assert.That(File.Exists(file.Path)).IsFalse();
        await Assert.That(resources.OwnedSpillFileCount).IsEqualTo(0);
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(() => file.ReadBlock()).Throws<ObjectDisposedException>();
        await Assert.That(Directory.Exists(resources.SpillDirectory)).IsFalse();
        await Assert.That(resources.CleanupFailures).IsEmpty();
    }

    /// <summary>Corrupt headers, checksums, lengths and truncated blocks fail before exposure.</summary>
    /// <param name="offset">The byte to corrupt, or minus one to truncate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(4)]
    [Arguments(8)]
    [Arguments(24)]
    [Arguments(28)]
    [Arguments(32)]
    [Arguments(-1)]
    public async Task CorruptDataIsRejected(int offset)
    {
        using var resources = new SqlQueryResources(ResourceBudget, ResourceBudget);
        var file = new SqlSpillFile(resources, MaximumBlockBytes);
        file.WriteBlock(Block);
        var stream = SpillStream(file);
        if (offset < 0)
        {
            stream.SetLength(TruncatedBytes);
        }
        else
        {
            stream.Position = offset;
            var value = stream.ReadByte();
            stream.Position = offset;
            stream.WriteByte((byte)(value ^ CorruptionMask));
        }

        await Assert.That(() => file.ReadBlock()).Throws<InvalidDataException>();
        file.Dispose();
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(resources.OwnedSpillFileCount).IsEqualTo(0);
    }

    /// <summary>Cancellation is observed before a block grows its file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationPrecedesWrite()
    {
        using var resources = new SqlQueryResources(ResourceBudget, ResourceBudget);
        using var file = new SqlSpillFile(resources, MaximumBlockBytes);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => file.WriteBlock([1], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(HeaderBytes);
        await Assert.That(() => file.ReadBlock(cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects a spill root occupied by a regular file and returns its quota.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SpillRootCannotBeAFile()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var existing = Path.Combine(root.FullName, "regular-file");
            await File.WriteAllTextAsync(existing, "file contents");
            using var resources = new SqlQueryResources(ResourceBudget, ResourceBudget, existing);
            await Assert.That(() => new SqlSpillFile(resources, MaximumBlockBytes)).Throws<IOException>();
            await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
            await Assert.That(resources.OwnedSpillFileCount).IsEqualTo(0);
            await Assert.That(await File.ReadAllTextAsync(existing)).IsEqualTo("file contents");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Rejects a frame header that was truncated after opening the reader.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TruncatedFrameHeaderAfterRewindFails()
    {
        using var resources = new SqlQueryResources(ResourceBudget, ResourceBudget);
        using var file = new SqlSpillFile(resources, MaximumBlockBytes);
        file.WriteBlock(Block);
        file.Rewind();
        SpillStream(file).SetLength(TruncatedBytes);
        await Assert.That(() => file.ReadBlock()).Throws<InvalidDataException>();
    }

    /// <summary>Checks malformed frame lengths below zero and beyond the remaining bytes.</summary>
    /// <param name="length">The corrupt frame length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(4)]
    public async Task InvalidFrameLengthFails(int length)
    {
        using var resources = new SqlQueryResources(ResourceBudget, ResourceBudget);
        using var file = new SqlSpillFile(resources, MaximumBlockBytes);
        file.WriteBlock(Block);
        var stream = SpillStream(file);
        stream.Position = HeaderBytes;
        var size = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(size, length);
        stream.Write(size);
        await Assert.That(() => file.ReadBlock()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects the file header before any directory or file is created.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HeaderOverQuotaCreatesNoFile()
    {
        using var resources = new SqlQueryResources(ResourceBudget, HeaderBytes - 1);
        var error = await Assert.That(() => new SqlSpillFile(resources, MaximumBlockBytes)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_spill_bytes");
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(Directory.Exists(resources.SpillDirectory)).IsFalse();
    }

    /// <summary>Prevents appending to a run after its reader opens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadingSealsRunAgainstAppends()
    {
        using var resources = new SqlQueryResources(ResourceBudget, ResourceBudget);
        using var file = new SqlSpillFile(resources, MaximumBlockBytes);
        file.Rewind();
        await Assert.That(() => file.WriteBlock(Block)).Throws<InvalidOperationException>();
        await Assert.That(file.ReadBlock()).IsNull();
    }

    /// <summary>Accesses the live stream to inject corrupt frames.</summary>
    /// <param name="file">Owned spill file.</param>
    /// <returns>Live stream handle.</returns>
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_stream")]
    private static extern ref FileStream SpillStream(SqlSpillFile file);
}
