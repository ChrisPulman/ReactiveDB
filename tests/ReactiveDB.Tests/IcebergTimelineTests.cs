// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises selection from the Iceberg snapshot log at a point in time.</summary>
public sealed class IcebergTimelineTests
{
    /// <summary>Timestamp of the second logged activation.</summary>
    private const long SecondActivation = 2000;

    /// <summary>Identifier of the second snapshot.</summary>
    private const long SecondSnapshot = 2;

    /// <summary>Nonzero offset used to test instant comparison.</summary>
    private const int OffsetHours = 5;

    /// <summary>Instant immediately before the first activation.</summary>
    private const long BeforeFirst = 999;

    /// <summary>Instant after every fixture snapshot.</summary>
    private const long AfterAll = 6000;

    /// <summary>Metadata with a rollback, simultaneous log entries and an unlogged staged snapshot.</summary>
    private const string Timeline = """
        {
          "format-version": 2,
          "current-snapshot-id": 2,
          "snapshots": [
            {"snapshot-id": 1, "timestamp-ms": 1000, "manifest-list": "one.avro", "schema-id": 11},
            {"snapshot-id": 2, "timestamp-ms": 2000, "manifest-list": "two.avro", "schema-id": 12},
            {"snapshot-id": 3, "timestamp-ms": 5000, "manifest-list": "staged.avro", "schema-id": 13}
          ],
          "snapshot-log": [
            {"timestamp-ms": 1000, "snapshot-id": 1},
            {"timestamp-ms": 2000, "snapshot-id": 2},
            {"timestamp-ms": 3000, "snapshot-id": 1},
            {"timestamp-ms": 4000, "snapshot-id": 1},
            {"timestamp-ms": 4000, "snapshot-id": 2}
          ]
        }
        """;

    /// <summary>Selects the last log entry at or before the requested instant, including rollbacks and ties.</summary>
    /// <param name="milliseconds">Requested Unix time in milliseconds.</param>
    /// <param name="expectedId">Expected snapshot identifier.</param>
    /// <param name="expectedManifest">Expected manifest list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1000L, 1L, "one.avro")]
    [Arguments(1999L, 1L, "one.avro")]
    [Arguments(2000L, 2L, "two.avro")]
    [Arguments(2999L, 2L, "two.avro")]
    [Arguments(3000L, 1L, "one.avro")]
    [Arguments(3999L, 1L, "one.avro")]
    [Arguments(4000L, 2L, "two.avro")]
    [Arguments(6000L, 2L, "two.avro")]
    public async Task SelectsLoggedSnapshot(long milliseconds, long expectedId, string expectedManifest)
    {
        await using var stream = Json(Timeline);
        var snapshot = await IcebergTable.ReadSnapshotAtAsync(stream, DateTimeOffset.FromUnixTimeMilliseconds(milliseconds), CancellationToken.None);
        await Assert.That(snapshot).IsNotNull();
        await Assert.That(snapshot!.SnapshotId).IsEqualTo(expectedId);
        await Assert.That(snapshot.ManifestList).IsEqualTo(expectedManifest);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Compares instants regardless of the requested time's offset.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UsesInstantRatherThanLocalClock()
    {
        await using var stream = Json(Timeline);
        var at = DateTimeOffset.FromUnixTimeMilliseconds(SecondActivation).ToOffset(TimeSpan.FromHours(OffsetHours));
        var snapshot = await IcebergTable.ReadSnapshotAtAsync(stream, at, CancellationToken.None);
        await Assert.That(snapshot).IsNotNull();
        await Assert.That(snapshot!.SnapshotId).IsEqualTo(SecondSnapshot);
    }

    /// <summary>Returns no snapshot before the first logged activation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BeforeFirstLogEntryReturnsNull()
    {
        await using var stream = Json(Timeline);
        var snapshot = await IcebergTable.ReadSnapshotAtAsync(stream, DateTimeOffset.FromUnixTimeMilliseconds(BeforeFirst), CancellationToken.None);
        await Assert.That(snapshot).IsNull();
    }

    /// <summary>Returns no snapshot when the log is absent or empty, even if snapshots exist.</summary>
    /// <param name="json">Metadata with no activation history.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"format-version\":2,\"current-snapshot-id\":1,\"snapshots\":[{\"snapshot-id\":1,\"manifest-list\":\"one.avro\"}]}")]
    [Arguments("{\"format-version\":2,\"current-snapshot-id\":1,\"snapshots\":[{\"snapshot-id\":1,\"manifest-list\":\"one.avro\"}],\"snapshot-log\":[]}")]
    [Arguments("{\"format-version\":2,\"current-snapshot-id\":-1,\"snapshots\":[],\"snapshot-log\":[]}")]
    public async Task MissingOrEmptyLogReturnsNull(string json)
    {
        await using var stream = Json(json);
        var snapshot = await IcebergTable.ReadSnapshotAtAsync(stream, DateTimeOffset.FromUnixTimeMilliseconds(AfterAll), CancellationToken.None);
        await Assert.That(snapshot).IsNull();
    }

    /// <summary>Creates a caller-owned metadata stream.</summary>
    /// <param name="json">Metadata JSON.</param>
    /// <returns>UTF-8 metadata stream.</returns>
    private static MemoryStream Json(string json) => new(System.Text.Encoding.UTF8.GetBytes(json));
}
