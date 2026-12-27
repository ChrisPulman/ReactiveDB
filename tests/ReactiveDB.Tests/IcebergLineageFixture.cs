// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Builds small Iceberg tables with metadata version 3. These files are not independent fixtures.</summary>
internal sealed class IcebergLineageFixture
{
    /// <summary>Data file path.</summary>
    internal const string DataPath = "data.parquet";

    /// <summary>Deletion vector file path.</summary>
    internal const string VectorPath = "deletes.puffin";

    /// <summary>Metadata file path.</summary>
    internal const string MetadataPath = "metadata.json";

    /// <summary>Manifest field for the file path.</summary>
    private const string PathField = "file_path";

    /// <summary>Manifest field for the content kind.</summary>
    private const string ContentField = "content";

    /// <summary>Offset of the vector after the file identifier.</summary>
    private const long BlobOffset = 4;

    /// <summary>Manifest list path.</summary>
    private const string ListPath = "list.avro";

    /// <summary>Manifest list schema.</summary>
    private const string ListSchema = """
        {"type":"record","name":"list","fields":[{"name":"manifest_path","type":"string"},{"name":"content","type":"int"},{"name":"sequence_number","type":"long"},
        {"name":"partition_spec_id","type":"int"},{"name":"first_row_id","type":["null","long"]},{"name":"key_metadata","type":["null","bytes"]}]}
        """;

    /// <summary>Manifest entries of data files.</summary>
    private readonly List<IReadOnlyDictionary<string, object?>> _data = [];

    /// <summary>Manifest entries of delete files.</summary>
    private readonly List<IReadOnlyDictionary<string, object?>> _deletes = [];

    /// <summary>Gets the table files.</summary>
    internal LakehouseFixture Table { get; } = new();

    /// <summary>Gets or sets the schema fields.</summary>
    internal string Fields { get; set; } = """{"id":1,"name":"n","required":false,"type":"int"}""";

    /// <summary>Gets or sets the partition specifications.</summary>
    internal string Specifications { get; set; } = """{"spec-id":0,"fields":[]}""";

    /// <summary>Gets or sets the Avro fields of the partition record.</summary>
    internal string PartitionFields { get; set; } = string.Empty;

    /// <summary>Gets or sets additional members of the metadata object.</summary>
    internal string MetadataMembers { get; set; } = "\"next-row-id\":0";

    /// <summary>Gets or sets additional members of the snapshot object.</summary>
    internal string SnapshotMembers { get; set; } = "\"first-row-id\":0";

    /// <summary>Gets changed manifest list values by field name.</summary>
    internal Dictionary<string, object?> Manifest { get; } = [];

    /// <summary>Gets changed manifest list values of the delete manifest by field name.</summary>
    internal Dictionary<string, object?> DeleteManifest { get; } = [];

    /// <summary>Creates the footer that describes one deletion vector.</summary>
    /// <param name="length">Frame length.</param>
    /// <param name="cardinality">Cardinality.</param>
    /// <returns>Footer JSON.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Footer(int length, long cardinality) =>
        $$"""{"blobs":[{"type":"deletion-vector-v1","fields":[],"snapshot-id":-1,"sequence-number":-1,"offset":4,"length":{{length}},"""
        + $$""" "properties":{"referenced-data-file":"{{DataPath}}","cardinality":"{{cardinality}}"} }]}""";

    /// <summary>Adds a data file with consecutive integers.</summary>
    /// <param name="rowCount">Number of rows.</param>
    /// <param name="changes">Changed entry values.</param>
    /// <returns>Completion.</returns>
    internal async Task AddNumbersAsync(int rowCount, params (string Name, object? Value)[] changes) =>
        AddData(await LakehouseFixture.ParquetAsync([ParquetField.Scalar("n", typeof(int)).WithFieldId(1)], DeltaLogFixture.Numbers(rowCount)), rowCount, changes);

    /// <summary>Adds a data file.</summary>
    /// <param name="content">File content.</param>
    /// <param name="rowCount">Declared rows.</param>
    /// <param name="changes">Changed entry values.</param>
    internal void AddData(byte[] content, long rowCount, params (string Name, object? Value)[] changes)
    {
        var entry = Entry(DataPath, content, rowCount, changes);
        _data.Add(entry);
    }

    /// <summary>Adds a deletion vector for the data file.</summary>
    /// <param name="frame">Deletion vector frame.</param>
    /// <param name="cardinality">Declared cardinality.</param>
    /// <param name="changes">Changed entry values.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddVector(byte[] frame, long cardinality, params (string Name, object? Value)[] changes) =>
        AddVector(frame, Footer(frame.Length, cardinality), cardinality, changes);

    /// <summary>Adds a deletion vector with an explicit Puffin footer.</summary>
    /// <param name="frame">Deletion vector frame.</param>
    /// <param name="footer">Footer JSON.</param>
    /// <param name="cardinality">Declared cardinality.</param>
    /// <param name="changes">Changed entry values.</param>
    internal void AddVector(byte[] frame, string footer, long cardinality, params (string Name, object? Value)[] changes)
    {
        (string Name, object? Value)[] values =
        [
            (ContentField, 1), ("file_format", "PUFFIN"), ("referenced_data_file", DataPath), ("content_offset", BlobOffset), ("content_size_in_bytes", (long)frame.Length), .. changes,
        ];
        _deletes.Add(Entry(VectorPath, DeletionBitmapFixture.Puffin(frame, footer), cardinality, values));
    }

    /// <summary>Adds a position delete file.</summary>
    /// <param name="positions">Deleted positions.</param>
    /// <returns>Completion.</returns>
    internal async Task AddPositionsAsync(params long[] positions)
    {
        var rows = new IReadOnlyDictionary<string, object?>[positions.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { [PathField] = DataPath, ["pos"] = positions[index] };
        }

        var content = await LakehouseFixture.ParquetAsync([ParquetField.Scalar(PathField, typeof(string)), ParquetField.Scalar("pos", typeof(long))], rows);
        _deletes.Add(Entry("positions.parquet", content, positions.Length, (ContentField, 1)));
    }

    /// <summary>Writes the manifests and metadata, then starts a scan.</summary>
    /// <param name="options">Scan options.</param>
    /// <returns>Table rows.</returns>
    internal async Task<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> OpenAsync(IcebergReadOptions options)
    {
        await WriteAsync();
        await using var metadata = new MemoryStream(Table.Files[MetadataPath]);
        var snapshot = await IcebergTable.ReadSnapshotAsync(metadata, null, CancellationToken.None);
        return IcebergTable.ReadAsync(snapshot!, options, Table.Resolve, CancellationToken.None);
    }

    /// <summary>Reads all rows as sorted text.</summary>
    /// <param name="options">Scan options.</param>
    /// <returns>Rows.</returns>
    internal async Task<string[]> ReadAsync(IcebergReadOptions? options = null) => await LakehouseFixture.DescribeAsync(await OpenAsync(options ?? new()));

    /// <summary>Writes the manifests and metadata.</summary>
    /// <returns>Completion.</returns>
    internal async Task WriteAsync()
    {
        var entrySchema = $$"""
            {"type":"record","name":"entry","fields":[{"name":"status","type":"int"},{"name":"sequence_number","type":["null","long"]},{"name":"data_file","type":{"type":"record","name":"file","fields":[
            {"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"partition","type":{"type":"record","name":"part","fields":[{{PartitionFields}}]} },
            {"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"},{"name":"first_row_id","type":["null","long"]},{"name":"referenced_data_file","type":["null","string"]},
            {"name":"content_offset","type":["null","long"]},{"name":"content_size_in_bytes","type":["null","long"]},{"name":"key_metadata","type":["null","bytes"]}]} }]}
            """;
        var list = new List<IReadOnlyDictionary<string, object?>> { ListRow("data.avro", 0, Manifest) };
        Table.Files["data.avro"] = await AvroAsync(entrySchema, _data);
        if (_deletes.Count != 0)
        {
            list.Add(ListRow("deletes.avro", 1, DeleteManifest));
            Table.Files["deletes.avro"] = await AvroAsync(entrySchema, _deletes);
        }

        Table.Files[ListPath] = await AvroAsync(ListSchema, list);
        Table.Write(MetadataPath, $$"""
            {"format-version":3,"current-snapshot-id":1,"current-schema-id":0,"schemas":[{"type":"struct","schema-id":0,"fields":[{{Fields}}]}],"partition-specs":[{{Specifications}}],
            "snapshots":[{"snapshot-id":1,"manifest-list":"{{ListPath}}","schema-id":0,{{SnapshotMembers}}}],{{MetadataMembers}}}
            """);
    }

    /// <summary>Creates one manifest list row.</summary>
    /// <param name="path">Manifest path.</param>
    /// <param name="content">Manifest content.</param>
    /// <param name="changes">Changed values.</param>
    /// <returns>The row.</returns>
    private static Dictionary<string, object?> ListRow(string path, int content, Dictionary<string, object?> changes)
    {
        var row = new Dictionary<string, object?>
        {
            ["manifest_path"] = path,
            [ContentField] = content,
            ["sequence_number"] = 1L,
            ["partition_spec_id"] = 0,
            ["first_row_id"] = content == 0 ? 0L : null,
            ["key_metadata"] = null,
        };
        foreach (var change in changes)
        {
            row[change.Key] = change.Value;
        }

        return row;
    }

    /// <summary>Encodes Avro records.</summary>
    /// <param name="schema">Writer schema.</param>
    /// <param name="rows">Records.</param>
    /// <returns>File content.</returns>
    private static async Task<byte[]> AvroAsync(string schema, List<IReadOnlyDictionary<string, object?>> rows)
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return output.ToArray();
    }

    /// <summary>Stores one file and creates its manifest entry.</summary>
    /// <param name="path">File path.</param>
    /// <param name="content">File content.</param>
    /// <param name="count">Declared records.</param>
    /// <param name="changes">Changed values.</param>
    /// <returns>The entry.</returns>
    private Dictionary<string, object?> Entry(string path, byte[] content, long count, params (string Name, object? Value)[] changes)
    {
        var file = new Dictionary<string, object?>
        {
            [ContentField] = 0,
            [PathField] = path,
            ["file_format"] = "PARQUET",
            ["partition"] = new Dictionary<string, object?>(),
            ["record_count"] = count,
            ["file_size_in_bytes"] = (long)content.Length,
            ["first_row_id"] = null,
            ["referenced_data_file"] = null,
            ["content_offset"] = null,
            ["content_size_in_bytes"] = null,
            ["key_metadata"] = null,
        };
        var entry = new Dictionary<string, object?> { ["status"] = 1, ["sequence_number"] = null, ["data_file"] = file };
        foreach (var (name, value) in changes)
        {
            (entry.ContainsKey(name) ? entry : file)[name] = value;
        }

        Table.Files[(string)file[PathField]!] = content;
        return entry;
    }
}
