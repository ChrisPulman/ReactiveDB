// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures selection of the same snapshot through current, named, and historical metadata.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Iceberg snapshot selection")]
public class IcebergHistoryBenchmarks
{
    /// <summary>Timestamp of the snapshot selected by each benchmark.</summary>
    private const long TimestampMilliseconds = 2000;

    /// <summary>Metadata containing two snapshots and a branch pointing to the current snapshot.</summary>
    private readonly byte[] _metadata = """
        {
          "format-version": 2,
          "current-snapshot-id": 9,
          "refs": { "production": { "type": "branch", "snapshot-id": 9 } },
          "snapshots": [
            { "snapshot-id": 8, "timestamp-ms": 1000, "manifest-list": "older.avro", "schema-id": 3 },
            { "snapshot-id": 9, "timestamp-ms": 2000, "manifest-list": "current.avro", "schema-id": 3 }
          ],
          "snapshot-log": [
            { "timestamp-ms": 1000, "snapshot-id": 8 },
            { "timestamp-ms": 2000, "snapshot-id": 9 }
          ]
        }
        """u8.ToArray();

    /// <summary>Timestamp selecting the current snapshot from the history.</summary>
    private readonly DateTimeOffset _timestamp = DateTimeOffset.FromUnixTimeMilliseconds(TimestampMilliseconds);

    /// <summary>Reads the current snapshot.</summary>
    /// <returns>The selected snapshot.</returns>
    [Benchmark(Baseline = true)]
    public async Task<IcebergSnapshot?> Current()
    {
        await using var stream = new MemoryStream(_metadata, writable: false);
        return await IcebergTable.ReadSnapshotAsync(stream, null, CancellationToken.None);
    }

    /// <summary>Reads the snapshot selected by a named branch.</summary>
    /// <returns>The selected snapshot.</returns>
    [Benchmark]
    public async Task<IcebergSnapshot?> NamedReference()
    {
        await using var stream = new MemoryStream(_metadata, writable: false);
        return await IcebergTable.ReadReferenceAsync(stream, "production", CancellationToken.None);
    }

    /// <summary>Reads the snapshot selected by its historical timestamp.</summary>
    /// <returns>The selected snapshot.</returns>
    [Benchmark]
    public async Task<IcebergSnapshot?> Historical()
    {
        await using var stream = new MemoryStream(_metadata, writable: false);
        return await IcebergTable.ReadSnapshotAtAsync(stream, _timestamp, CancellationToken.None);
    }
}
