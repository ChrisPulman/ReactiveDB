// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that equality deletes preserve physical position-delete coordinates.</summary>
public sealed class IcebergEqualityMixedTests
{
    /// <summary>Applies both delete kinds independently of their manifest entry order.</summary>
    /// <param name="positionsFirst">Whether the position-delete entry precedes the equality entry.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PreservesPhysicalPositionsWhenCombiningDeletes(bool positionsFirst)
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        const string positionKey = "positions";
        const int equalityContent = 2;
        var positionFiles = await IcebergPositionFixture.CreateAsync(position: 2);
        files[positionKey] = positionFiles[positionKey];
        var equality = DeleteEntry("keys", files["keys"].Length, equalityContent, [1]);
        var positions = DeleteEntry(positionKey, files[positionKey].Length, 1, null);
        IReadOnlyDictionary<string, object?>[] entries = positionsFirst ? [positions, equality] : [equality, positions];
        const string schema = """
            {"type":"record","name":"manifest_entry","fields":[
            {"name":"status","type":"int"},{"name":"snapshot_id","type":["null","long"]},
            {"name":"sequence_number","type":["null","long"]},{"name":"file_sequence_number","type":["null","long"]},
            {"name":"data_file","type":{"type":"record","name":"data_file","fields":[
            {"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},
            {"name":"partition","type":{"type":"record","name":"partition","fields":[]}},
            {"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"},
            {"name":"equality_ids","type":["null",{"type":"array","items":"int"}]}]}}]}
            """;
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, entries.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        files["deletes"] = stream.ToArray();

        var count = 0;
        await foreach (var row in IcebergEqualityFixture.ReadAsync(files))
        {
            await Assert.That(row["id"]).IsNull();
            await Assert.That(row["region"]).IsEqualTo("north");
            count++;
        }

        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Creates an inherited-sequence entry for one delete file.</summary>
    /// <param name="path">Resolver path of the delete file.</param>
    /// <param name="length">Encoded file length.</param>
    /// <param name="content">Delete content code.</param>
    /// <param name="equalityIds">Equality field identifiers, or null for position deletes.</param>
    /// <returns>The manifest entry.</returns>
    private static Dictionary<string, object?> DeleteEntry(string path, long length, int content, object?[]? equalityIds) => new()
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
            ["partition"] = new Dictionary<string, object?>(),
            ["record_count"] = 1L,
            ["file_size_in_bytes"] = length,
            ["equality_ids"] = equalityIds,
        },
    };
}
