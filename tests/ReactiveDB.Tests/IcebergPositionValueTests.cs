// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks partition values and explicit sequences in encoded position-delete manifests.</summary>
public sealed class IcebergPositionValueTests
{
    /// <summary>Matching partition value.</summary>
    private const string MatchingPartition = "north";

    /// <summary>Position-delete file resolver key.</summary>
    private const string PositionPath = "positions";

    /// <summary>Number of data records.</summary>
    private const long DataCount = 3;

    /// <summary>Applies position deletes only to the matching partition value.</summary>
    /// <param name="partition">Partition value recorded on the delete file.</param>
    /// <param name="expected">Expected surviving row identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(MatchingPartition, "0,2")]
    [Arguments("south", "0,1,2")]
    public async Task PartitionValueControlsDeleteApplicability(string partition, string expected)
    {
        var files = await IcebergPositionFixture.CreateAsync();
        files["records"] = await ManifestAsync("data", files["data"].Length, 0, MatchingPartition, null);
        files["deletes"] = await ManifestAsync(PositionPath, files[PositionPath].Length, 1, partition, null);

        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();

        var identifiers = new List<object?>();
        foreach (var row in rows)
        {
            identifiers.Add(row["id"]);
        }

        await Assert.That(string.Join(",", identifiers)).IsEqualTo(expected);
    }

    /// <summary>Uses an explicit delete entry sequence even when the manifest supplies a different sequence.</summary>
    /// <param name="inherited">Delete manifest sequence number.</param>
    /// <param name="explicitSequence">Delete entry sequence number.</param>
    /// <param name="expected">Expected surviving row identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(9L, 1L, "0,1,2")]
    [Arguments(1L, 3L, "0,2")]
    public async Task ExplicitDeleteSequenceOverridesManifest(long inherited, long explicitSequence, string expected)
    {
        var files = await IcebergPositionFixture.CreateAsync(deleteSequence: inherited);
        files["records"] = await ManifestAsync("data", files["data"].Length, 0, MatchingPartition, null);
        files["deletes"] = await ManifestAsync(PositionPath, files[PositionPath].Length, 1, MatchingPartition, explicitSequence);

        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();

        var identifiers = new List<object?>();
        foreach (var row in rows)
        {
            identifiers.Add(row["id"]);
        }

        await Assert.That(string.Join(",", identifiers)).IsEqualTo(expected);
    }

    /// <summary>Encodes a manifest containing a string partition value and optional entry sequence.</summary>
    /// <param name="path">Data or delete file path.</param>
    /// <param name="length">Encoded file length.</param>
    /// <param name="content">Data or position-delete content code.</param>
    /// <param name="partition">Partition field value.</param>
    /// <param name="sequence">Explicit sequence, or null to inherit.</param>
    /// <returns>The encoded Avro manifest.</returns>
    private static async Task<byte[]> ManifestAsync(string path, long length, int content, string partition, long? sequence)
    {
        const string schema = """{"type":"record","name":"manifest_entry","fields":[{"name":"status","type":"int"},{"name":"snapshot_id","type":["null","long"]},{"name":"sequence_number","type":["null","long"]},{"name":"file_sequence_number","type":["null","long"]},{"name":"data_file","type":{"type":"record","name":"data_file","fields":[{"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"partition","type":{"type":"record","name":"partition","fields":[{"name":"region","type":"string"}]}},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}""";
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?>
            {
                ["status"] = 1,
                ["snapshot_id"] = null,
                ["sequence_number"] = sequence,
                ["file_sequence_number"] = null,
                ["data_file"] = new Dictionary<string, object?>
                {
                    ["content"] = content,
                    ["file_path"] = path,
                    ["file_format"] = "AVRO",
                    ["partition"] = new Dictionary<string, object?> { ["region"] = partition },
                    ["record_count"] = content == 0 ? DataCount : 1L,
                    ["file_size_in_bytes"] = length,
                },
            },
        ];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return stream.ToArray();
    }
}
