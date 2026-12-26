// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Writes small lake tables with a history.</summary>
internal static class LakeTables
{
    /// <summary>First snapshot.</summary>
    internal const long First = 11;

    /// <summary>Snapshot that deletes a position and a value.</summary>
    internal const long Second = 22;

    /// <summary>Time of the first version, in milliseconds since 1970.</summary>
    internal const long Start = 1_767_225_600_400;

    /// <summary>Milliseconds of a day.</summary>
    internal const long Day = 86_400_000;

    /// <summary>Location in which the table claims to have been written.</summary>
    private const string Location = "s3://lake/orders";

    /// <summary>Name of the data file.</summary>
    private const string DataFile = "part.avro";

    /// <summary>Column with the numbers.</summary>
    private const string Id = "id";

    /// <summary>Column with the regions.</summary>
    private const string Region = "region";

    /// <summary>Rows of the data file.</summary>
    private const int Rows = 5;

    /// <summary>Directory with the versions of a Delta Lake table.</summary>
    private const string LogFolder = "_delta_log";

    /// <summary>Directory with the metadata.</summary>
    private const string Metadata = "metadata";

    /// <summary>Name of the manifest that lists the rows.</summary>
    private const string RowManifest = "m-data";

    /// <summary>Second value, version or sequence number.</summary>
    private const int Two = 2;

    /// <summary>Value of a file that holds deleted values.</summary>
    private const int EqualityContent = 2;

    /// <summary>Writes an Iceberg table. The second snapshot deletes the row at position 1 (id 2) and the rows whose id is 4.</summary>
    /// <param name="directory">Table directory.</param>
    /// <returns>Completion of the write.</returns>
    internal static async Task WriteIcebergAsync(string directory)
    {
        const int deletedId = 4;
        const long positionField = 2_147_483_545;
        const string dataSchema = """
            {"type":"record","name":"row","fields":[{"name":"id","type":["null","int"],"field-id":1},{"name":"region","type":["null","string"],"field-id":2}]}
            """;
        const string valueSchema = """{"type":"record","name":"deleted","fields":[{"name":"old_id","type":["null","int"],"field-id":1}]}""";
        var positionSchema = $$"""
            {"type":"record","name":"positions","fields":[{"name":"file_path","type":"string","field-id":{{positionField + 1}}},{"name":"pos","type":"long","field-id":{{positionField}}}]}
            """;
        var data = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < Rows; index++)
        {
            data[index] = new Dictionary<string, object?> { [Id] = index + 1, [Region] = index % Two == 0 ? "north" : "south" };
        }

        _ = Directory.CreateDirectory(Path.Combine(directory, "data"));
        _ = Directory.CreateDirectory(Path.Combine(directory, Metadata));
        await WriteAsync(directory, $"data/{DataFile}", dataSchema, data);
        await WriteAsync(directory, "data/positions.avro", positionSchema, [new Dictionary<string, object?> { ["file_path"] = $"{Location}/data/{DataFile}", ["pos"] = 1L }]);
        await WriteAsync(directory, "data/values.avro", valueSchema, [new Dictionary<string, object?> { ["old_id"] = deletedId }]);
        await WriteManifestAsync(directory, RowManifest, $"data/{DataFile}", 0, Rows, First);
        await WriteManifestAsync(directory, "m-positions", "data/positions.avro", 1, 1, Second);
        await WriteManifestAsync(directory, "m-values", "data/values.avro", EqualityContent, 1, Second);
        await WriteListAsync(directory, "snap-11", [(RowManifest, 0, 1)]);
        await WriteListAsync(directory, "snap-22", [(RowManifest, 0, 1), ("m-positions", 1, Two), ("m-values", 1, Two)]);
        var metadata = $$"""
            {"format-version":2,"table-uuid":"t","location":"{{Location}}","last-sequence-number":2,"last-updated-ms":{{Start + Day}},"last-column-id":2,
            "current-schema-id":0,"schemas":[{"type":"struct","schema-id":0,"fields":[{"id":1,"name":"id","required":false,"type":"int"},{"id":2,"name":"region","required":false,"type":"string"}]}],
            "default-spec-id":0,"partition-specs":[{"spec-id":0,"fields":[]}],"last-partition-id":999,"default-sort-order-id":0,"sort-orders":[{"order-id":0,"fields":[]}],
            "properties":{"owner":"tests"},"current-snapshot-id":{{Second}},
            "refs":{"main":{"snapshot-id":{{Second}},"type":"branch"},"v1":{"snapshot-id":{{First}},"type":"tag"} },
            "snapshots":[
            {"snapshot-id":{{First}},"sequence-number":1,"timestamp-ms":{{Start}},"summary":{"operation":"append","total-records":"5"},"manifest-list":"{{Location}}/metadata/snap-11.avro","schema-id":0},
            {"snapshot-id":{{Second}},"parent-snapshot-id":{{First}},"sequence-number":2,"timestamp-ms":{{Start + Day}},"summary":{"operation":"delete","total-records":"5","total-delete-files":"2"},
            "manifest-list":"{{Location}}/metadata/snap-22.avro","schema-id":0}],
            "snapshot-log":[{"timestamp-ms":{{Start}},"snapshot-id":{{First}}},{"timestamp-ms":{{Start + Day}},"snapshot-id":{{Second}}}],"metadata-log":[]}
            """;
        await File.WriteAllTextAsync(Path.Combine(directory, Metadata, "v2.metadata.json"), metadata);
    }

    /// <summary>Writes a Delta Lake table with three versions: one row, two rows, and only the second row.</summary>
    /// <param name="directory">Table directory.</param>
    /// <returns>Completion of the write.</returns>
    internal static async Task WriteDeltaAsync(string directory)
    {
        const string schema = """
            {\"type\":\"struct\",\"fields\":[{\"name\":\"id\",\"type\":\"integer\",\"nullable\":true,\"metadata\":{}},{\"name\":\"region\",\"type\":\"string\",\"nullable\":true,\"metadata\":{}}]}
            """;
        await WriteParquetAsync(Path.Combine(directory, "region=n", "a.parquet"), 1);
        await WriteParquetAsync(Path.Combine(directory, "region=s", "b.parquet"), Two);
        var add = """{"add":{"path":"region=n/a.parquet","partitionValues":{"region":"n"},"size":100,"modificationTime":1,"dataChange":true,"stats":"{\"numRecords\":1}"}}""";
        await WriteLogAsync(directory, 0, """{"protocol":{"minReaderVersion":1,"minWriterVersion":2}}""", Describe(schema), add);
        add = """{"add":{"path":"region=s/b.parquet","partitionValues":{"region":"s"},"size":200,"modificationTime":1,"dataChange":true,"stats":"{\"numRecords\":1}"}}""";
        await WriteLogAsync(directory, 1, add);
        await WriteLogAsync(directory, Two, """{"remove":{"path":"region=n/a.parquet","deletionTimestamp":1,"dataChange":true}}""");

        static string Describe(string text) =>
            $$$$"""{"metaData":{"id":"x","name":"orders","format":{"provider":"parquet","options":{}},"schemaString":"{{{{text.Trim()}}}}","partitionColumns":["region"],"configuration":{}}}""";
    }

    /// <summary>Adds a version that changes no file, as another program does.</summary>
    /// <param name="directory">Table directory.</param>
    /// <param name="version">Number after the newest version.</param>
    /// <returns>Completion of the write.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task AddVersionAsync(string directory, long version) => WriteLogAsync(directory, version);

    /// <summary>Gets the file that describes a version, which another program can delete.</summary>
    /// <param name="directory">Table directory.</param>
    /// <param name="version">Number.</param>
    /// <returns>Full path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string LogFile(string directory, long version) => Path.Combine(directory, LogFolder, $"{version:D20}.json");

    /// <summary>Writes one version.</summary>
    /// <param name="directory">Table directory.</param>
    /// <param name="version">Number.</param>
    /// <param name="actions">Lines after the commit information.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task WriteLogAsync(string directory, long version, params string[] actions)
    {
        _ = Directory.CreateDirectory(Path.Combine(directory, LogFolder));
        var text = new StringBuilder($$$$"""{"commitInfo":{"timestamp":{{{{Start + (version * Day)}}}},"operation":"WRITE","operationParameters":{"mode":"Append"}}}""");
        foreach (var action in actions)
        {
            _ = text.Append('\n').Append(action);
        }

        await File.WriteAllTextAsync(LogFile(directory, version), text.Append('\n').ToString());
    }

    /// <summary>Writes a Parquet file with one row.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="id">Value.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task WriteParquetAsync(string path, int id)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = File.Create(path);
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Id] = id }];
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), new Dictionary<string, Type> { [Id] = typeof(int) }, file, CancellationToken.None);
    }

    /// <summary>Writes a manifest list.</summary>
    /// <param name="directory">Table directory.</param>
    /// <param name="name">File name without extension.</param>
    /// <param name="manifests">Names, contents and sequence numbers of the manifests.</param>
    /// <returns>Completion of the write.</returns>
    private static Task WriteListAsync(string directory, string name, (string Name, int Content, long Sequence)[] manifests)
    {
        const string schema = """
            {"type":"record","name":"manifest_list","fields":[{"name":"manifest_path","type":"string"},{"name":"manifest_length","type":"long"},{"name":"partition_spec_id","type":"int"},
            {"name":"content","type":"int"},{"name":"sequence_number","type":"long"},{"name":"min_sequence_number","type":"long"},{"name":"added_snapshot_id","type":"long"}]}
            """;
        var rows = Array.ConvertAll(manifests, manifest => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["manifest_path"] = $"{Location}/metadata/{manifest.Name}.avro",
            ["manifest_length"] = new FileInfo(Path.Combine(directory, Metadata, $"{manifest.Name}.avro")).Length,
            ["partition_spec_id"] = 0,
            ["content"] = manifest.Content,
            ["sequence_number"] = manifest.Sequence,
            ["min_sequence_number"] = manifest.Sequence,
            ["added_snapshot_id"] = manifest.Sequence == 1 ? First : Second,
        });
        return WriteAsync(directory, $"metadata/{name}.avro", schema, rows);
    }

    /// <summary>Writes a manifest with one file.</summary>
    /// <param name="directory">Table directory.</param>
    /// <param name="name">File name without extension.</param>
    /// <param name="path">Path of the file in the table.</param>
    /// <param name="content">Kind of its contents.</param>
    /// <param name="count">Number of its records.</param>
    /// <param name="snapshot">Snapshot that added it.</param>
    /// <returns>Completion of the write.</returns>
    private static Task WriteManifestAsync(string directory, string name, string path, int content, long count, long snapshot)
    {
        const string schema = """
            {"type":"record","name":"manifest_entry","fields":[{"name":"status","type":"int"},{"name":"snapshot_id","type":["null","long"]},{"name":"sequence_number","type":["null","long"]},
            {"name":"file_sequence_number","type":["null","long"]},{"name":"data_file","type":{"type":"record","name":"data_file","fields":[{"name":"content","type":"int"},
            {"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"partition","type":{"type":"record","name":"partition","fields":[]}},
            {"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"},{"name":"equality_ids","type":["null",{"type":"array","items":"int"}]}]}}]}
            """;
        var file = new Dictionary<string, object?>
        {
            ["content"] = content,
            ["file_path"] = $"{Location}/{path}",
            ["file_format"] = "AVRO",
            ["partition"] = new Dictionary<string, object?>(),
            ["record_count"] = count,
            ["file_size_in_bytes"] = new FileInfo(Path.Combine(directory, path)).Length,
            ["equality_ids"] = content == EqualityContent ? new object?[] { 1 } : null,
        };
        var entry = new Dictionary<string, object?> { ["status"] = 1, ["snapshot_id"] = snapshot, ["sequence_number"] = null, ["file_sequence_number"] = null, ["data_file"] = file };
        return WriteAsync(directory, $"metadata/{name}.avro", schema, [entry]);
    }

    /// <summary>Writes an Avro file.</summary>
    /// <param name="directory">Table directory.</param>
    /// <param name="path">Path in the table.</param>
    /// <param name="schema">Record schema.</param>
    /// <param name="rows">Records.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task WriteAsync(string directory, string path, string schema, IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var file = File.Create(Path.Combine(directory, path));
        await AvroFile.WriteAsync(file, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
    }
}
