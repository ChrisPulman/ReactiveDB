// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates v2 manifest-list descriptors used by position deletes.</summary>
public sealed class IcebergPositionListTests
{
    /// <summary>Data manifest path.</summary>
    private const string Records = "records";

    /// <summary>Delete manifest path.</summary>
    private const string Deletes = "deletes";

    /// <summary>Manifest sequence.</summary>
    private const long Sequence = 2;

    /// <summary>Avro schema for the manifest-list descriptors.</summary>
    private const string ListSchema = """{"type":"record","name":"manifest_list","fields":[{"name":"manifest_path","type":"string"},{"name":"manifest_length","type":"long"},{"name":"partition_spec_id","type":"int"},{"name":"content","type":"int"},{"name":"sequence_number","type":"long"},{"name":"min_sequence_number","type":"long"},{"name":"added_snapshot_id","type":"long"}]}""";

    /// <summary>Unknown manifest content code.</summary>
    private const int UnknownContent = 3;

    /// <summary>Repeating a delete manifest produces a duplicate live delete file path.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DuplicateDeleteManifest_RejectsDuplicateLiveDeleteFile()
    {
        var files = await IcebergPositionFixture.CreateAsync();
        await ReplaceListAsync(files, Row(Records, files[Records].Length, 0, 0), Row(Deletes, files[Deletes].Length, 1, 0), Row(Deletes, files[Deletes].Length, 1, 0));

        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects a manifest-list content code that is neither data nor deletes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnknownListContent_IsUnsupported()
    {
        var files = await IcebergPositionFixture.CreateAsync();
        await ReplaceListAsync(files, Row(Records, files[Records].Length, 0, 0), Row(Deletes, files[Deletes].Length, UnknownContent, 0));

        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a negative partition specification identifier in the manifest list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NegativePartitionSpecId_IsMalformed()
    {
        var files = await IcebergPositionFixture.CreateAsync();
        await ReplaceListAsync(files, Row(Records, files[Records].Length, 0, 0), Row(Deletes, files[Deletes].Length, 1, -1));

        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Missing delete sequences cannot silently default to the oldest sequence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingDeleteSequenceFails()
    {
        const string schema = """{"type":"record","name":"list","fields":[{"name":"manifest_path","type":"string"},{"name":"content","type":"int"}]}""";
        var files = await IcebergPositionFixture.CreateAsync();
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["manifest_path"] = Deletes, ["content"] = 1 }];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        files["list"] = stream.ToArray();
        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Encodes the supplied manifest-list records into the fixture.</summary>
    /// <param name="files">Resolver paths mapped to encoded files.</param>
    /// <param name="rows">Manifest-list records.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    private static async Task ReplaceListAsync(Dictionary<string, byte[]> files, params IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, ListSchema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        files["list"] = stream.ToArray();
    }

    /// <summary>Creates a v2 manifest-list descriptor.</summary>
    /// <param name="path">Manifest resolver path.</param>
    /// <param name="length">Encoded manifest length.</param>
    /// <param name="content">Manifest content code.</param>
    /// <param name="partitionSpecId">Partition specification identifier.</param>
    /// <returns>A manifest-list record.</returns>
    private static Dictionary<string, object?> Row(string path, long length, int content, int partitionSpecId) => new()
    {
        ["manifest_path"] = path,
        ["manifest_length"] = length,
        ["partition_spec_id"] = partitionSpecId,
        ["content"] = content,
        ["sequence_number"] = Sequence,
        ["min_sequence_number"] = Sequence,
        ["added_snapshot_id"] = 1L,
    };
}
