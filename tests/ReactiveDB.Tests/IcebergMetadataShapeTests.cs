// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks malformed Iceberg metadata shapes and integer fields.</summary>
public sealed class IcebergMetadataShapeTests
{
    /// <summary>Reports malformed metadata as a format error.</summary>
    /// <param name="json">Malformed metadata document.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[]")]
    [Arguments("true")]
    [Arguments("""{"format-version":"2"}""")]
    [Arguments("""{"format-version":true}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":"1"}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":true}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":1,"snapshots":{}}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":1,"snapshots":"invalid"}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":1,"snapshots":[true]}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":1,"snapshots":["invalid"]}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":1,"snapshots":[{"snapshot-id":"1","manifest-list":"list"}]}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":1,"snapshots":[{"snapshot-id":true,"manifest-list":"list"}]}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":1,"snapshots":[{"snapshot-id":1,"manifest-list":"list","schema-id":"1"}]}""")]
    [Arguments("""{"format-version":2,"current-snapshot-id":1,"snapshots":[{"snapshot-id":1,"manifest-list":"list","schema-id":true}]}""")]
    public async Task RejectsMalformedMetadataShapes(string json)
    {
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(json));
        await Assert.That(async () => await IcebergTable.ReadSnapshotAsync(source, null, CancellationToken.None)).Throws<FormatException>();
    }
}
