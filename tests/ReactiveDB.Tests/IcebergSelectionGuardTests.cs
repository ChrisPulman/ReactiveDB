// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Argument and cancellation guards for Iceberg snapshot selection.</summary>
public sealed class IcebergSelectionGuardTests
{
    /// <summary>Rejects a missing metadata stream for reference selection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadReferenceAsync_NullMetadata_Throws() =>
        await Assert.That(static async () => await IcebergTable.ReadReferenceAsync(null!, "main", CancellationToken.None)).Throws<ArgumentNullException>();

    /// <summary>Rejects a missing metadata stream for time selection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadSnapshotAtAsync_NullMetadata_Throws() =>
        await Assert.That(static async () => await IcebergTable.ReadSnapshotAtAsync(null!, DateTimeOffset.UnixEpoch, CancellationToken.None)).Throws<ArgumentNullException>();

    /// <summary>Rejects a null reference name and leaves the caller's stream open.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadReferenceAsync_NullName_ThrowsAndLeavesStreamOpen()
    {
        await using var metadata = Metadata();
        await Assert.That(async () => await IcebergTable.ReadReferenceAsync(metadata, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(metadata.CanRead).IsTrue();
    }

    /// <summary>Rejects an empty reference name and leaves the caller's stream open.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadReferenceAsync_EmptyName_ThrowsAndLeavesStreamOpen()
    {
        await using var metadata = Metadata();
        await Assert.That(async () => await IcebergTable.ReadReferenceAsync(metadata, string.Empty, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(metadata.CanRead).IsTrue();
    }

    /// <summary>Honors reference selection cancellation without disposing the metadata stream.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadReferenceAsync_Canceled_LeavesStreamOpen()
    {
        await using var metadata = Metadata();
        await Assert.That(async () => await IcebergTable.ReadReferenceAsync(metadata, "main", new(true))).Throws<OperationCanceledException>();
        await Assert.That(metadata.CanRead).IsTrue();
    }

    /// <summary>Honors time selection cancellation without disposing the metadata stream.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadSnapshotAtAsync_Canceled_LeavesStreamOpen()
    {
        await using var metadata = Metadata();
        await Assert.That(async () => await IcebergTable.ReadSnapshotAtAsync(metadata, DateTimeOffset.UnixEpoch, new(true))).Throws<OperationCanceledException>();
        await Assert.That(metadata.CanRead).IsTrue();
    }

    /// <summary>Creates a caller-owned metadata stream.</summary>
    /// <returns>The metadata stream.</returns>
    private static MemoryStream Metadata() => new("""{"format-version":2,"current-snapshot-id":-1}"""u8.ToArray());
}
