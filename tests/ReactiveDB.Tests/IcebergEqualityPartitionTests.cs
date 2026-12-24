// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks partition scope of equality deletes in encoded manifests.</summary>
public sealed class IcebergEqualityPartitionTests
{
    /// <summary>Equality content discriminator.</summary>
    private const int EqualityContent = 2;

    /// <summary>Applies equality deletes to matching partitions and global deletes to partitioned data.</summary>
    /// <param name="partition">Delete partition, or null for an unpartitioned delete.</param>
    /// <param name="expected">Expected surviving identifiers in file order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("north", "2,null")]
    [Arguments("south", "1,1,2,null")]
    [Arguments(null, "2,null")]
    public async Task PartitionScopeControlsEqualityDeleteApplicability(string? partition, string expected)
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        files["records"] = await ManifestAsync("data", files["data"].Length, 0, "north");
        files["deletes"] = await ManifestAsync("keys", files["keys"].Length, EqualityContent, partition);

        var identifiers = new List<string>();
        await foreach (var row in IcebergEqualityFixture.ReadAsync(files))
        {
            identifiers.Add(row["id"]?.ToString() ?? "null");
        }

        await Assert.That(string.Join(",", identifiers)).IsEqualTo(expected);
    }

    /// <summary>Encodes an entry with a bucket partition or an empty global partition.</summary>
    /// <param name="path">File resolver key.</param>
    /// <param name="length">Encoded file size.</param>
    /// <param name="content">Data or equality-delete content code.</param>
    /// <param name="partition">Bucket value, or null for an empty partition.</param>
    /// <returns>The encoded Avro manifest.</returns>
    private static async Task<byte[]> ManifestAsync(string path, long length, int content, string? partition)
    {
        const string partitionedSchema = """{"type":"record","name":"manifest_entry","fields":[{"name":"status","type":"int"},{"name":"snapshot_id","type":["null","long"]},{"name":"sequence_number","type":["null","long"]},{"name":"file_sequence_number","type":["null","long"]},{"name":"data_file","type":{"type":"record","name":"data_file","fields":[{"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"partition","type":{"type":"record","name":"partition","fields":[{"name":"bucket","type":"string"}]}},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"},{"name":"equality_ids","type":["null",{"type":"array","items":"int"}]}]}}]}""";
        var schema = partition is null
            ? partitionedSchema.Replace("{\"name\":\"bucket\",\"type\":\"string\"}", string.Empty, StringComparison.Ordinal)
            : partitionedSchema;
        const long dataCount = 4;
        var partitionValues = new Dictionary<string, object?>();
        if (partition is not null)
        {
            partitionValues["bucket"] = partition;
        }

        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?>
            {
                ["status"] = 1,
                ["snapshot_id"] = null,
                ["sequence_number"] = null,
                ["file_sequence_number"] = null,
                ["data_file"] = new Dictionary<string, object?>
                {
                    ["content"] = content,
                    ["file_path"] = path,
                    ["file_format"] = "AVRO",
                    ["partition"] = partitionValues,
                    ["record_count"] = content == 0 ? dataCount : 1L,
                    ["file_size_in_bytes"] = length,
                    ["equality_ids"] = content == EqualityContent ? new object?[] { 1 } : null,
                },
            },
        ];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return stream.ToArray();
    }
}
