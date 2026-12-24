// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates encoded Iceberg v2 manifests and equality-delete data.</summary>
internal static class IcebergEqualityFixture
{
    /// <summary>Region name.</summary>
    private const string North = "north";

    /// <summary>Region field identifier.</summary>
    private const int RegionId = 2;

    /// <summary>Equality file content code.</summary>
    private const int EqualityContent = 2;

    /// <summary>Surviving non-null identifier.</summary>
    private const int OtherId = 2;

    /// <summary>Number of data rows.</summary>
    private const int DataCount = 4;

    /// <summary>Data field name.</summary>
    private const string IdField = "id";

    /// <summary>Region field name.</summary>
    private const string RegionField = "region";

    /// <summary>Equality-key resolver path.</summary>
    private const string KeysPath = "keys";

    /// <summary>Creates data followed by delete manifests with inherited sequence numbers.</summary>
    /// <param name="dataSequence">Data manifest sequence number.</param>
    /// <param name="deleteSequence">Delete manifest sequence number.</param>
    /// <param name="ids">Equality field IDs.</param>
    /// <param name="status">Delete entry status.</param>
    /// <param name="count">Declared delete file record count.</param>
    /// <returns>Encoded files indexed by resolver path.</returns>
    internal static async Task<Dictionary<string, byte[]>> CreateAsync(
        long dataSequence = 2,
        long deleteSequence = 3,
        int[]? ids = null,
        int status = 1,
        long count = 1)
    {
        const string dataSchema = """{"type":"record","name":"row","fields":[{"name":"id","type":["null","int"]},{"name":"region","type":["null","string"]}]}""";
        const string keySchema = """{"type":"record","name":"equality_delete","fields":[{"name":"old_id","type":["null","int"]},{"name":"region","type":["null","string"]}]}""";
        const string listSchema = """{"type":"record","name":"manifest_list","fields":[{"name":"manifest_path","type":"string"},{"name":"manifest_length","type":"long"},{"name":"partition_spec_id","type":"int"},{"name":"content","type":"int"},{"name":"sequence_number","type":"long"},{"name":"min_sequence_number","type":"long"},{"name":"added_snapshot_id","type":"long"}]}""";
        IReadOnlyDictionary<string, object?>[] dataRows =
        [
            new Dictionary<string, object?> { [IdField] = 1, [RegionField] = North },
            new Dictionary<string, object?> { [IdField] = 1, [RegionField] = "south" },
            new Dictionary<string, object?> { [IdField] = OtherId, [RegionField] = null },
            new Dictionary<string, object?> { [IdField] = null, [RegionField] = North },
        ];
        IReadOnlyDictionary<string, object?>[] keyRows = [new Dictionary<string, object?> { ["old_id"] = 1, [RegionField] = North }];
        var data = await EncodeAsync(dataSchema, dataRows);
        var keys = await EncodeAsync(keySchema, keyRows);
        var records = await ManifestAsync("data", data.Length, DataCount, 0, 1, []);
        var deletes = await ManifestAsync(KeysPath, keys.Length, count, EqualityContent, status, ids ?? [1]);
        IReadOnlyDictionary<string, object?>[] listRows = [ManifestRow("records", records.Length, 0, dataSequence), ManifestRow("deletes", deletes.Length, 1, deleteSequence)];
        return new(StringComparer.Ordinal) { ["list"] = await EncodeAsync(listSchema, listRows), ["records"] = records, ["deletes"] = deletes, ["data"] = data, [KeysPath] = keys };
    }

    /// <summary>Reads the fixture snapshot with stable field resolution.</summary>
    /// <param name="files">Encoded files indexed by resolver path.</param>
    /// <returns>Snapshot rows.</returns>
    internal static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Dictionary<string, byte[]> files)
    {
        return IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Open, Resolve, CancellationToken.None);

        ValueTask<Stream> Open(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], false));
        }
    }

    /// <summary>Resolves a stable field ID to its file-specific column name.</summary>
    /// <param name="path">File resolver path.</param>
    /// <param name="fieldId">Stable Iceberg field ID.</param>
    /// <returns>The column path, or null for an unknown field.</returns>
    internal static IReadOnlyList<string>? Resolve(string path, int fieldId) => fieldId switch
    {
        1 => [path == KeysPath ? "old_id" : IdField],
        RegionId => [RegionField],
        _ => null,
    };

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
    /// <param name="ids">Equality field IDs.</param>
    /// <returns>The encoded manifest.</returns>
    private static Task<byte[]> ManifestAsync(string path, long length, long count, int content, int status, int[] ids)
    {
        const string schema = """{"type":"record","name":"manifest_entry","fields":[{"name":"status","type":"int"},{"name":"snapshot_id","type":["null","long"]},{"name":"sequence_number","type":["null","long"]},{"name":"file_sequence_number","type":["null","long"]},{"name":"data_file","type":{"type":"record","name":"data_file","fields":[{"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"partition","type":{"type":"record","name":"partition","fields":[]}},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"},{"name":"equality_ids","type":{"type":"array","items":"int"}}]}}]}""";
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
                    ["equality_ids"] = Array.ConvertAll(ids, static id => (object?)id),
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
