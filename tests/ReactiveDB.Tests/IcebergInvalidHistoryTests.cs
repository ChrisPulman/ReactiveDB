// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Validates malformed Iceberg snapshot history.</summary>
public sealed class IcebergInvalidHistoryTests
{
    /// <summary>Rejects malformed snapshot-log shapes, entries, fields, and ordering.</summary>
    /// <param name="log">Malformed snapshot-log JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("{}")]
    [Arguments("[null]")]
    [Arguments("[1]")]
    [Arguments("[{}]")]
    [Arguments("[{\"timestamp-ms\":100}]")]
    [Arguments("[{\"snapshot-id\":1}]")]
    [Arguments("[{\"timestamp-ms\":\"100\",\"snapshot-id\":1}]")]
    [Arguments("[{\"timestamp-ms\":100.5,\"snapshot-id\":1}]")]
    [Arguments("[{\"timestamp-ms\":100,\"snapshot-id\":\"1\"}]")]
    [Arguments("[{\"timestamp-ms\":100,\"snapshot-id\":1.5}]")]
    [Arguments("[{\"timestamp-ms\":100,\"snapshot-id\":-1}]")]
    [Arguments("[{\"timestamp-ms\":100,\"snapshot-id\":1},{\"timestamp-ms\":99,\"snapshot-id\":1}]")]
    public async Task RejectsMalformedSnapshotLog(string log)
    {
        var json = $$"""{"format-version":2,"snapshots":[{"snapshot-id":1,"manifest-list":"list"}],"snapshot-log":{{log}}}""";
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(json));
        await Assert.That(async () => await IcebergTable.ReadSnapshotAtAsync(source, DateTimeOffset.UnixEpoch.AddSeconds(1), CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects a history entry whose selected snapshot is absent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingSelectedSnapshot()
    {
        await using var source = new MemoryStream("""{"format-version":2,"snapshots":[{"snapshot-id":1,"manifest-list":"list"}],"snapshot-log":[{"timestamp-ms":100,"snapshot-id":2}]}"""u8.ToArray());
        await Assert.That(async () => await IcebergTable.ReadSnapshotAtAsync(source, DateTimeOffset.UnixEpoch.AddSeconds(1), CancellationToken.None)).Throws<FormatException>();
    }
}
