// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks timestamp and identifier precision when selecting Iceberg snapshots.</summary>
public sealed class IcebergTimePrecisionTests
{
    /// <summary>Ticks before the epoch for the fractional millisecond fixture.</summary>
    private const long NegativeHalfMillisecondTicks = -5_000;

    /// <summary>Snapshot identifier before the epoch.</summary>
    private const long BeforeEpochSnapshotId = 2;

    /// <summary>Transition timestamp in Unix milliseconds.</summary>
    private const long TransitionMilliseconds = 1_000;

    /// <summary>Snapshot identifier exceeding exact double integer precision.</summary>
    private const long LargeSnapshotId = 9_007_199_254_740_993;

    /// <summary>Retains the snapshot before the epoch at a negative fractional millisecond.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SelectsSnapshotAtNegativeFractionalMillisecond()
    {
        await using var metadata = Metadata();
        var instant = DateTimeOffset.UnixEpoch.AddTicks(NegativeHalfMillisecondTicks);

        var snapshot = await IcebergTable.ReadSnapshotAtAsync(metadata, instant, CancellationToken.None);

        await Assert.That(snapshot!.SnapshotId).IsEqualTo(BeforeEpochSnapshotId);
        await Assert.That(snapshot.ManifestList).IsEqualTo("before.avro");
    }

    /// <summary>Selects the previous snapshot one tick before a transition.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SelectsSnapshotImmediatelyBeforeTransition()
    {
        await using var metadata = Metadata();
        var instant = DateTimeOffset.FromUnixTimeMilliseconds(TransitionMilliseconds).AddTicks(-1);

        var snapshot = await IcebergTable.ReadSnapshotAtAsync(metadata, instant, CancellationToken.None);

        await Assert.That(snapshot!.SnapshotId).IsEqualTo(1L);
        await Assert.That(snapshot.ManifestList).IsEqualTo("epoch.avro");
    }

    /// <summary>Preserves a snapshot identifier that cannot be represented exactly as a double.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SelectsSnapshotWithLargeIdentifierExactly()
    {
        await using var metadata = Metadata();
        var instant = DateTimeOffset.FromUnixTimeMilliseconds(TransitionMilliseconds);

        var snapshot = await IcebergTable.ReadSnapshotAtAsync(metadata, instant, CancellationToken.None);

        await Assert.That(snapshot!.SnapshotId).IsEqualTo(LargeSnapshotId);
        await Assert.That(snapshot.ManifestList).IsEqualTo("large.avro");
    }

    /// <summary>Creates metadata with transitions around the epoch and a large identifier.</summary>
    /// <returns>A caller-owned metadata stream.</returns>
    private static MemoryStream Metadata() => new("""
        {"format-version":2,"current-snapshot-id":9007199254740993,
         "snapshot-log":[
           {"timestamp-ms":-1,"snapshot-id":2},
           {"timestamp-ms":0,"snapshot-id":1},
           {"timestamp-ms":1000,"snapshot-id":9007199254740993}],
         "snapshots":[
           {"snapshot-id":2,"manifest-list":"before.avro"},
           {"snapshot-id":1,"manifest-list":"epoch.avro"},
           {"snapshot-id":9007199254740993,"manifest-list":"large.avro"}]}
        """u8.ToArray());
}
