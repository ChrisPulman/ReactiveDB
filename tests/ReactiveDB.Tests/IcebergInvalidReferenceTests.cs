// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Rejects invalid Iceberg named snapshot references.</summary>
public sealed class IcebergInvalidReferenceTests
{
    /// <summary>Rejects absent, malformed, ambiguous, or unresolved references.</summary>
    /// <param name="metadata">Metadata document containing the invalid reference.</param>
    /// <param name="name">Reference requested by the caller.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("""{"format-version":2,"refs":{}}""", "release")]
    [Arguments("""{"format-version":2,"refs":{"other":{"type":"branch","snapshot-id":1}}}""", "release")]
    [Arguments("""{"format-version":2,"refs":[]}""", "release")]
    [Arguments("""{"format-version":2,"refs":{"release":[]}}""", "release")]
    [Arguments("""{"format-version":2,"refs":{"release":{"type":"unknown","snapshot-id":1}},"snapshots":[{"snapshot-id":1,"manifest-list":"list"}]}""", "release")]
    [Arguments("""{"format-version":2,"refs":{"release":{"type":42,"snapshot-id":1}},"snapshots":[{"snapshot-id":1,"manifest-list":"list"}]}""", "release")]
    [Arguments("""{"format-version":2,"refs":{"release":{"snapshot-id":1}},"snapshots":[{"snapshot-id":1,"manifest-list":"list"}]}""", "release")]
    [Arguments("""{"format-version":2,"current-snapshot-id":-2}""", "main")]
    [Arguments("""{"format-version":2,"refs":{"a":{"type":"branch","snapshot-id":1},"a":{"type":"branch","snapshot-id":1}},"snapshots":[{"snapshot-id":1,"manifest-list":"list"}]}""", "a")]
    [Arguments("""{"format-version":2,"refs":{"release":{"type":"branch","snapshot-id":-1}}}""", "release")]
    [Arguments("""{"format-version":2,"refs":{"release":{"type":"branch","snapshot-id":1.5}}}""", "release")]
    [Arguments("""{"format-version":2,"refs":{"release":{"type":"branch","snapshot-id":"1"}}}""", "release")]
    [Arguments("""{"format-version":2,"refs":{"release":{"type":"branch"}}}""", "release")]
    [Arguments("""{"format-version":2,"current-snapshot-id":2,"refs":{"main":{"type":"branch","snapshot-id":1}},"snapshots":[{"snapshot-id":1,"manifest-list":"list"}]}""", "main")]
    [Arguments("""{"format-version":2,"current-snapshot-id":1,"refs":{"main":{"type":"tag","snapshot-id":1}},"snapshots":[{"snapshot-id":1,"manifest-list":"list"}]}""", "main")]
    [Arguments("""{"format-version":2,"refs":{"release":{"type":"branch","snapshot-id":1}},"snapshots":[]}""", "release")]
    public async Task RejectsInvalidReference(string metadata, string name)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(metadata));
        await Assert.That(async () => await IcebergTable.ReadReferenceAsync(stream, name, CancellationToken.None)).Throws<FormatException>();
    }
}
