// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises Iceberg snapshot selection in the Native AOT consumer.</summary>
internal static class IcebergChecks
{
    /// <summary>Checks named references and snapshot-log rollback selection.</summary>
    /// <returns>Whether both selections match their metadata.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const long rollbackTime = 3000;
        const long releaseSnapshotId = 2;
        await using var stream = new MemoryStream("""
            {"format-version":2,"current-snapshot-id":1,
             "refs":{"release":{"snapshot-id":2,"type":"tag"}},
             "snapshots":[{"snapshot-id":1,"manifest-list":"first.avro"},
                          {"snapshot-id":2,"manifest-list":"second.avro"}],
             "snapshot-log":[{"timestamp-ms":1000,"snapshot-id":1},
                             {"timestamp-ms":2000,"snapshot-id":2},
                             {"timestamp-ms":3000,"snapshot-id":1}]}
            """u8.ToArray());
        var reference = await IcebergTable.ReadReferenceAsync(stream, "release", CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var snapshot = await IcebergTable.ReadSnapshotAtAsync(stream, DateTimeOffset.FromUnixTimeMilliseconds(rollbackTime), CancellationToken.None).ConfigureAwait(false);
        return reference is { SnapshotId: releaseSnapshotId, ManifestList: "second.avro" }
            && snapshot is { SnapshotId: 1, ManifestList: "first.avro" }
            && stream.CanRead
            && await IcebergFormatChecks.VerifyAsync().ConfigureAwait(false);
    }
}
#endif
