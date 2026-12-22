// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Selection of snapshots through named Iceberg references.</summary>
public sealed class IcebergNamedSnapshotTests
{
    /// <summary>Current snapshot ID.</summary>
    private const int Current = 2;

    /// <summary>Current schema.</summary>
    private const int Schema = 4;

    /// <summary>Selects the snapshot and schema associated with the exact branch or tag name.</summary>
    /// <param name="name">Reference name to resolve.</param>
    /// <param name="identifier">Expected snapshot identifier.</param>
    /// <param name="manifest">Expected manifest list location.</param>
    /// <param name="schema">Expected snapshot schema identifier.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("release", 2L, "tag.avro", 20)]
    [Arguments("Release", 3L, "branch.avro", 30)]
    [Arguments("main", 1L, "main.avro", 10)]
    public async Task ReadReferenceAsync_ExplicitReference_SelectsMatchingSnapshot(string name, long identifier, string manifest, int schema)
    {
        await using var stream = Json("""
            {"format-version":2,"current-snapshot-id":1,
             "refs":{"main":{"snapshot-id":1,"type":"branch"},
                     "release":{"snapshot-id":2,"type":"tag"},
                     "Release":{"snapshot-id":3,"type":"branch"}},
             "snapshots":[{"snapshot-id":1,"manifest-list":"main.avro","schema-id":10},
                          {"snapshot-id":2,"manifest-list":"tag.avro","schema-id":20},
                          {"snapshot-id":3,"manifest-list":"branch.avro","schema-id":30}]}
            """);

        var snapshot = await IcebergTable.ReadReferenceAsync(stream, name, CancellationToken.None);

        await Assert.That(snapshot).IsEqualTo(new(identifier, manifest, schema));
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Resolves an implicit main reference to the current snapshot in either supported format.</summary>
    /// <param name="version">Iceberg metadata format version.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task ReadReferenceAsync_ImplicitMain_SelectsCurrentSnapshot(int version)
    {
        await using var stream = Json($$"""
            {"format-version":{{version}},"current-snapshot-id":2,
             "snapshots":[{"snapshot-id":1,"manifest-list":"previous.avro"},
                          {"snapshot-id":2,"manifest-list":"current.avro","schema-id":4}]}
            """);

        var snapshot = await IcebergTable.ReadReferenceAsync(stream, "main", CancellationToken.None);

        await Assert.That(snapshot).IsEqualTo(new(Current, "current.avro", Schema));
    }

    /// <summary>Returns no snapshot for an empty table with an implicit main reference.</summary>
    /// <param name="metadata">Empty table metadata.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("{\"format-version\":1}")]
    [Arguments("{\"format-version\":2,\"current-snapshot-id\":-1}")]
    public async Task ReadReferenceAsync_EmptyImplicitMain_ReturnsNull(string metadata)
    {
        await using var stream = Json(metadata);

        var snapshot = await IcebergTable.ReadReferenceAsync(stream, "main", CancellationToken.None);

        await Assert.That(snapshot).IsNull();
    }

    /// <summary>Creates a caller-owned UTF-8 metadata stream.</summary>
    /// <param name="text">Metadata JSON.</param>
    /// <returns>The metadata stream.</returns>
    private static MemoryStream Json(string text) => new(Encoding.UTF8.GetBytes(text));
}
