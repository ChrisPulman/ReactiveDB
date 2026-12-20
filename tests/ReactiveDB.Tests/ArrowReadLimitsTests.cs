// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Verifies bounded IPC reader arguments before enumeration starts.</summary>
public sealed class ArrowReadLimitsTests
{
    /// <summary>Preserves independent byte, row and cell limits without narrowing.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesLimits()
    {
        const long rows = (long)int.MaxValue + 1;
        var limits = new ArrowReadLimits(long.MaxValue, rows, 1);
        await Assert.That(limits.MaxBytes).IsEqualTo(long.MaxValue);
        await Assert.That(limits.MaxRows).IsEqualTo(rows);
        await Assert.That(limits.MaxCells).IsEqualTo(1L);
    }

    /// <summary>Each limit must be strictly positive.</summary>
    /// <param name="limit">Invalid budget.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    public async Task RejectsNonpositiveLimits(long limit)
    {
        await Assert.That(() => new ArrowReadLimits(limit, 1, 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ArrowReadLimits(1, limit, 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ArrowReadLimits(1, 1, limit)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Explicitly bounded overloads cannot silently fall back to unrestricted reading.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingLimits()
    {
        await Assert.That(static () => ArrowIpc.ReadBatchesAsync(Stream.Null, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => ArrowIpc.ReadFileBatchesAsync(Stream.Null, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => ArrowIpc.ReadStreamAsync(Stream.Null, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => ArrowIpc.ReadFileAsync(Stream.Null, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Row and batch readers reject missing input synchronously.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingSource()
    {
        var limits = new ArrowReadLimits(1, 1, 1);
        await Assert.That(() => ArrowIpc.ReadBatchesAsync(null!, limits, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowIpc.ReadFileBatchesAsync(null!, limits, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowIpc.ReadStreamAsync(null!, limits, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowIpc.ReadFileAsync(null!, limits, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Stream readers require readable input and file readers also require seeking.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInvalidStreams()
    {
        var limits = new ArrowReadLimits(1, 1, 1);
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.That(() => ArrowIpc.ReadBatchesAsync(closed, limits, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => ArrowIpc.ReadStreamAsync(closed, limits, CancellationToken.None)).Throws<ArgumentException>();
        await using var sequential = new GZipStream(new MemoryStream(), CompressionMode.Decompress);
        await Assert.That(() => ArrowIpc.ReadFileBatchesAsync(sequential, limits, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => ArrowIpc.ReadFileAsync(sequential, limits, CancellationToken.None)).Throws<ArgumentException>();
    }
}
