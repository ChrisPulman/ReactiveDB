// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Reads Delta checkpoints and Iceberg version 3 tables with deletion vectors in the native package consumer.</summary>
internal static class LakehouseChecks
{
    /// <summary>Data file of both tables.</summary>
    private const string DataPath = "data.parquet";

    /// <summary>File without deleted rows.</summary>
    private const string OtherPath = "other.parquet";

    /// <summary>Physical column name.</summary>
    private const string PhysicalName = "p1";

    /// <summary>Logical column name.</summary>
    private const string LogicalName = "n";

    /// <summary>Rows in each data file.</summary>
    private const int RowCount = 31;

    /// <summary>Row that both deletion vectors contain.</summary>
    private const int DeletedRow = 3;

    /// <summary>Reads both table formats.</summary>
    /// <returns>Whether every table has the expected rows.</returns>
    internal static async Task<bool> VerifyAsync() =>
        await VerifyDeltaAsync().ConfigureAwait(false) && await VerifyIcebergAsync().ConfigureAwait(false);

    /// <summary>Loads a V2 checkpoint with a sidecar, an inline deletion vector and mapped names, then rejects a damaged vector.</summary>
    /// <returns>Whether the snapshot has the expected rows.</returns>
    private static async Task<bool> VerifyDeltaAsync()
    {
        const int deletedRows = 6;
        const string checkpoint = "00000000000000000000.checkpoint.6374b053-df23-479b-b2cf-c9c550132b49.json";
        var data = await EncodeAsync(ParquetField.Scalar(PhysicalName, typeof(int)).WithFieldId(1), Numbers()).ConfigureAwait(false);
        const string action = "add";
        var add = new Dictionary<string, object?> { [action] = new Dictionary<string, object?> { ["path"] = OtherPath } };
        var sidecar = await EncodeAsync(ParquetField.Struct(action, [ParquetField.Scalar("path", typeof(string))]), [add]).ConfigureAwait(false);
        var log = """
            {"checkpointMetadata":{"version":0}}
            {"protocol":{"minReaderVersion":3,"minWriterVersion":7,"readerFeatures":["columnMapping","deletionVectors","v2Checkpoint"],"writerFeatures":["columnMapping","deletionVectors","v2Checkpoint"]}}
            {"metaData":{"format":{"provider":"parquet"},"partitionColumns":[],"configuration":{"delta.columnMapping.mode":"id"},"schemaString":"{\"type\":\"struct\",\"fields\":[{\"name\":\"n\",\"type\":\"integer\",
            """.TrimEnd()
            + """
            \"metadata\":{\"delta.columnMapping.id\":1,\"delta.columnMapping.physicalName\":\"p1\"}}]}"}}
            {"add":{"path":"data.parquet","deletionVector":{"storageType":"i","pathOrInlineDv":"^Bg9^0rr910000000000iXQKl0rr91000f55c8Xg0@@D72lkbi5=-{L","sizeInBytes":44,"cardinality":6}}}

            """
            + $$$"""{"sidecar":{"path":"part.parquet","sizeInBytes":{{{sidecar.Length}}}}}""";
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [$"_delta_log/{checkpoint}"] = System.Text.Encoding.UTF8.GetBytes(log),
            ["_delta_log/_sidecars/part.parquet"] = sidecar,
            [DataPath] = data,
            [OtherPath] = data,
        };
        string[] names = [checkpoint];
        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, Resolver(files), (_, _) => names.ToAsyncEnumerable(), CancellationToken.None).ConfigureAwait(false);
        var rows = await snapshot.ReadAsync(Resolver(files), CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != RowCount + RowCount - deletedRows || !Equals(rows[DeletedRow][LogicalName], DeletedRow + 1 + 1))
        {
            return false;
        }

        files[$"_delta_log/{checkpoint}"] = System.Text.Encoding.UTF8.GetBytes(log.Replace("0rr9100", "0rr9200", StringComparison.Ordinal));
        try
        {
            snapshot = await DeltaLakeSnapshot.LoadAsync(0, Resolver(files), (_, _) => names.ToAsyncEnumerable(), CancellationToken.None).ConfigureAwait(false);
            _ = await snapshot.ReadAsync(Resolver(files), CancellationToken.None).CountAsync().ConfigureAwait(false);
            return false;
        }
        catch (FormatException)
        {
            return true;
        }
    }

    /// <summary>Reads version 3 metadata with a Puffin deletion vector, a default value and row lineage.</summary>
    /// <returns>Whether the logical rows are complete.</returns>
    private static async Task<bool> VerifyIcebergAsync()
    {
        const long firstRow = 100;
        const int added = 7;
        const string listSchema = """
            {"type":"record","name":"list","fields":[{"name":"manifest_path","type":"string"},{"name":"content","type":"int"},{"name":"sequence_number","type":"long"},
            {"name":"partition_spec_id","type":"int"},{"name":"first_row_id","type":["null","long"]}]}
            """;
        var metadata = """
            {"format-version":3,"current-snapshot-id":1,"current-schema-id":0,"next-row-id":131,"partition-specs":[{"spec-id":0,"fields":[]}],
            "schemas":[{"schema-id":0,"fields":[{"id":1,"name":"n","required":true,"type":"long"},{"id":2,"name":"added","required":true,"type":"int","initial-default":7}]}],
            "snapshots":[{"snapshot-id":1,"schema-id":0,"first-row-id":100,"manifest-list":"list.avro"}]}
            """u8.ToArray();
        var data = await EncodeAsync(ParquetField.Scalar(PhysicalName, typeof(int)).WithFieldId(1), Numbers()).ConfigureAwait(false);
        var frame = Convert.FromHexString("00000022D1D339640100000000000000000000003A3000000100000000000000100000000300DC8BE776");
        var vector = Puffin(frame);
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [DataPath] = data,
            ["deletes.puffin"] = vector,
            ["data.avro"] = await ManifestAsync(DataFile(0, DataPath, "PARQUET", RowCount, data.Length, null)).ConfigureAwait(false),
            ["deletes.avro"] = await ManifestAsync(DataFile(1, "deletes.puffin", "PUFFIN", 1, vector.Length, frame.Length)).ConfigureAwait(false),
            ["list.avro"] = await AvroAsync(listSchema, ListRow("data.avro", 0, firstRow), ListRow("deletes.avro", 1, null)).ConfigureAwait(false),
        };
        await using var source = new MemoryStream(metadata, false);
        var snapshot = await IcebergTable.ReadSnapshotAsync(source, null, CancellationToken.None).ConfigureAwait(false);
        var rows = await IcebergTable.ReadAsync(snapshot!, new IcebergReadOptions { IncludeRowId = true }, Resolver(files), CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        return rows.Length == RowCount - 1
            && Equals(rows[DeletedRow][LogicalName], DeletedRow + 1L)
            && Equals(rows[DeletedRow]["added"], added)
            && Equals(rows[DeletedRow]["_row_id"], firstRow + DeletedRow + 1);
    }

    /// <summary>Creates consecutive numbers.</summary>
    /// <returns>Physical rows.</returns>
    private static IReadOnlyDictionary<string, object?>[] Numbers()
    {
        var rows = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { [PhysicalName] = index };
        }

        return rows;
    }

    /// <summary>Opens in-memory table files.</summary>
    /// <param name="files">Files by path.</param>
    /// <returns>The resolver.</returns>
    private static Func<string, CancellationToken, ValueTask<Stream>> Resolver(Dictionary<string, byte[]> files) =>
        (path, _) => ValueTask.FromResult<Stream>(new MemoryStream(files[path], false));

    /// <summary>Writes one Parquet file.</summary>
    /// <param name="field">Only field.</param>
    /// <param name="rows">Rows.</param>
    /// <returns>File bytes.</returns>
    private static async Task<byte[]> EncodeAsync(ParquetField field, IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var output = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [field], output, CancellationToken.None).ConfigureAwait(false);
        return output.ToArray();
    }

    /// <summary>Writes one Avro file.</summary>
    /// <param name="schema">Record schema.</param>
    /// <param name="rows">Rows.</param>
    /// <returns>File bytes.</returns>
    private static async Task<byte[]> AvroAsync(string schema, params IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None).ConfigureAwait(false);
        return output.ToArray();
    }

    /// <summary>Writes a manifest with one added file.</summary>
    /// <param name="file">File record.</param>
    /// <returns>Manifest bytes.</returns>
    private static Task<byte[]> ManifestAsync(Dictionary<string, object?> file)
    {
        const string schema = """
            {"type":"record","name":"entry","fields":[{"name":"status","type":"int"},{"name":"data_file","type":{"type":"record","name":"file","fields":[
            {"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"},
            {"name":"referenced_data_file","type":["null","string"]},{"name":"content_offset","type":["null","long"]},{"name":"content_size_in_bytes","type":["null","long"]}]}}]}
            """;
        return AvroAsync(schema, new Dictionary<string, object?> { ["status"] = 1, ["data_file"] = file });
    }

    /// <summary>Describes one manifest file.</summary>
    /// <param name="content">Content kind.</param>
    /// <param name="path">File path.</param>
    /// <param name="format">File format.</param>
    /// <param name="count">Record count.</param>
    /// <param name="size">File size.</param>
    /// <param name="frame">Deletion vector size, or null for data.</param>
    /// <returns>The file record.</returns>
    private static Dictionary<string, object?> DataFile(int content, string path, string format, long count, long size, long? frame)
    {
        const long blobOffset = 4;
        return new()
        {
            ["content"] = content,
            ["file_path"] = path,
            ["file_format"] = format,
            ["record_count"] = count,
            ["file_size_in_bytes"] = size,
            ["referenced_data_file"] = frame is null ? null : DataPath,
            ["content_offset"] = frame is null ? null : blobOffset,
            ["content_size_in_bytes"] = frame,
        };
    }

    /// <summary>Describes one manifest.</summary>
    /// <param name="path">Manifest path.</param>
    /// <param name="content">Content kind.</param>
    /// <param name="firstRow">First assigned row.</param>
    /// <returns>The manifest list record.</returns>
    private static Dictionary<string, object?> ListRow(string path, int content, long? firstRow) => new()
    {
        ["manifest_path"] = path,
        ["content"] = content,
        ["sequence_number"] = 1L,
        ["partition_spec_id"] = 0,
        ["first_row_id"] = firstRow,
    };

    /// <summary>Wraps one deletion vector in a Puffin file.</summary>
    /// <param name="frame">Framed vector.</param>
    /// <returns>File bytes.</returns>
    private static byte[] Puffin(byte[] frame)
    {
        var magic = "PFA1"u8.ToArray();
        var footer = System.Text.Encoding.UTF8.GetBytes(
            $$"""{"blobs":[{"type":"deletion-vector-v1","fields":[1],"offset":4,"length":{{frame.Length}},"properties":{"referenced-data-file":"{{DataPath}}","cardinality":"1"} }]}""");
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        return [.. magic, .. frame, .. magic, .. footer, .. size, .. new byte[sizeof(int)], .. magic];
    }
}
#endif
