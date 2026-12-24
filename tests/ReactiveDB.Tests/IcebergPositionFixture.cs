// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates encoded Iceberg v2 manifests and position-delete data.</summary>
internal static class IcebergPositionFixture
{
    /// <summary>Number of data rows.</summary>
    private const int DataCount = 3;

    /// <summary>Gets the selected snapshot.</summary>
    internal static IcebergSnapshot Snapshot { get; } = new(1, "list", null);

    /// <summary>Creates data followed by delete manifests with inherited sequence numbers.</summary>
    /// <param name="dataSequence">Data manifest sequence number.</param>
    /// <param name="deleteSequence">Delete manifest sequence number.</param>
    /// <param name="content">Delete file content code.</param>
    /// <param name="status">Delete entry status.</param>
    /// <param name="position">Position stored in the delete row.</param>
    /// <param name="target">Data path stored in the delete row.</param>
    /// <param name="count">Declared delete file record count.</param>
    /// <returns>Encoded files indexed by resolver path.</returns>
    internal static async Task<Dictionary<string, byte[]>> CreateAsync(
        long dataSequence = 2,
        long deleteSequence = 2,
        int content = 1,
        int status = 1,
        long position = 1,
        string target = "data",
        long count = 1)
    {
        const string dataSchema = """{"type":"record","name":"row","fields":[{"name":"id","type":"int"}]}""";
        const string positionSchema = """
            {"type":"record","name":"position_delete","fields":[
            {"name":"file_path","type":"string","field-id":2147483546},{"name":"pos","type":"long","field-id":2147483545}]}
            """;
        const string listSchema = """{"type":"record","name":"manifest_list","fields":[{"name":"manifest_path","type":"string"},{"name":"manifest_length","type":"long"},{"name":"partition_spec_id","type":"int"},{"name":"content","type":"int"},{"name":"sequence_number","type":"long"},{"name":"min_sequence_number","type":"long"},{"name":"added_snapshot_id","type":"long"}]}""";
        var dataRows = new IReadOnlyDictionary<string, object?>[DataCount];
        for (var id = 0; id < dataRows.Length; id++)
        {
            dataRows[id] = new Dictionary<string, object?> { ["id"] = id };
        }

        IReadOnlyDictionary<string, object?>[] positionRows = [new Dictionary<string, object?> { ["file_path"] = target, ["pos"] = position }];
        var data = await EncodeAsync(dataSchema, dataRows);
        var positions = await EncodeAsync(positionSchema, positionRows);
        var records = await ManifestAsync("data", data.Length, DataCount, 0, 1);
        var deletes = await ManifestAsync("positions", positions.Length, count, content, status);
        IReadOnlyDictionary<string, object?>[] listRows = [ManifestRow("records", records.Length, 0, dataSequence), ManifestRow("deletes", deletes.Length, 1, deleteSequence)];
        return new(StringComparer.Ordinal) { ["list"] = await EncodeAsync(listSchema, listRows), ["records"] = records, ["deletes"] = deletes, ["data"] = data, ["positions"] = positions };
    }

    /// <summary>Creates a v2 manifest-list row.</summary>
    /// <param name="path">Manifest path.</param>
    /// <param name="length">Manifest length.</param>
    /// <param name="content">Manifest content code.</param>
    /// <param name="sequence">Inherited sequence number.</param>
    /// <returns>The manifest descriptor.</returns>
    private static Dictionary<string, object?> ManifestRow(string path, long length, int content, long sequence) => new()
    {
        ["manifest_path"] = path,
        ["manifest_length"] = length,
        ["partition_spec_id"] = 0,
        ["content"] = content,
        ["sequence_number"] = sequence,
        ["min_sequence_number"] = sequence,
        ["added_snapshot_id"] = 1L,
    };

    /// <summary>Creates a manifest whose entry inherits its sequence number.</summary>
    /// <param name="path">File path.</param>
    /// <param name="length">File length.</param>
    /// <param name="count">Declared record count.</param>
    /// <param name="content">File content code.</param>
    /// <param name="status">Entry status.</param>
    /// <returns>The encoded manifest.</returns>
    private static Task<byte[]> ManifestAsync(string path, long length, long count, int content, int status)
    {
        const string schema = """{"type":"record","name":"manifest_entry","fields":[{"name":"status","type":"int"},{"name":"snapshot_id","type":["null","long"]},{"name":"sequence_number","type":["null","long"]},{"name":"file_sequence_number","type":["null","long"]},{"name":"data_file","type":{"type":"record","name":"data_file","fields":[{"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"partition","type":{"type":"record","name":"partition","fields":[]}},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}""";
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?>
            {
                ["status"] = status,
                ["snapshot_id"] = null,
                ["sequence_number"] = null,
                ["file_sequence_number"] = null,
                ["data_file"] = new Dictionary<string, object?>
                {
                    ["content"] = content,
                    ["file_path"] = path,
                    ["file_format"] = "AVRO",
                    ["partition"] = new Dictionary<string, object?>(),
                    ["record_count"] = count,
                    ["file_size_in_bytes"] = length,
                },
            },
        ];
        return EncodeAsync(schema, rows);
    }

    /// <summary>Encodes records with the existing Avro writer.</summary>
    /// <param name="schema">Avro record schema.</param>
    /// <param name="rows">Records to encode.</param>
    /// <returns>Object-container bytes.</returns>
    private static async Task<byte[]> EncodeAsync(string schema, IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return stream.ToArray();
    }
}
