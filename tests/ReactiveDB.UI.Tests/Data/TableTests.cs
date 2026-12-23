// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks table formats made of several files, and ORC, which the application can only read.</summary>
public sealed class TableTests
{
    /// <summary>Data file shared by the table formats.</summary>
    private const string DataFile = "part.parquet";

    /// <summary>Rows stored in the data file.</summary>
    private const string Content = "1|one;2|two";

    /// <summary>Number of stored rows.</summary>
    private const long RowCount = 2;

    /// <summary>Uncompressed ORC file with the integers 1 and 2 in the column <c>v</c>.</summary>
    private const string OrcFile =
        "T1JD/gIECgYIARABGAMSBAgAEAASBAgAEAAaCggDEAAYAyAUKAIiBwgMEAEaAXYiAggDMAIIGxAAGICAECAAIAyC9AMDT1JDEw==";

    /// <summary>A directory with a transaction log opens as one Delta Lake table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsDeltaLakeTable()
    {
        using var directory = new TemporaryDirectory();
        await SaveAsync(directory.File(DataFile));
        const string fields = """{"type":"struct","fields":[{"name":"id","type":"long","nullable":true,"metadata":{}},{"name":"name","type":"string","nullable":true,"metadata":{}}]}""";
        var log = $$$$"""
            {"protocol":{"minReaderVersion":1,"minWriterVersion":2}}
            {"metaData":{"format":{"provider":"parquet"},"schemaString":"{{{{JsonEncodedText.Encode(fields)}}}}","partitionColumns":[],"configuration":{}}}
            {"add":{"path":"{{{{DataFile}}}}","partitionValues":{}}}
            """;
        _ = Directory.CreateDirectory(directory.File("_delta_log"));
        await File.WriteAllTextAsync(directory.File("_delta_log/00000000000000000000.json"), log);
        await Assert.That(await ReadAsync(directory.Path)).IsEqualTo(Content);
    }

    /// <summary>Metadata, manifest list and manifests lead to the rows of an Iceberg table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsIcebergTable()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(DataFile);
        await SaveAsync(path);
        const string list = """{"type":"record","name":"manifest_file","fields":[{"name":"manifest_path","type":"string"},{"name":"content","type":"int"}]}""";
        const string manifest = """
            {"type":"record","name":"manifest_entry","fields":[{"name":"status","type":"int"},{"name":"data_file","type":{"type":"record","name":"r2","fields":[
            {"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}
            """;
        _ = Directory.CreateDirectory(directory.File("metadata"));
        await WriteAsync(directory.File("metadata/list.avro"), list, new() { ["manifest_path"] = "/tables/sales/metadata/manifest.avro", ["content"] = 0 });
        var data = new Dictionary<string, object?>
        {
            ["content"] = 0,
            ["file_path"] = $"/tables/sales/{DataFile}",
            ["file_format"] = "PARQUET",
            ["record_count"] = RowCount,
            ["file_size_in_bytes"] = new FileInfo(path).Length,
        };
        await WriteAsync(directory.File("metadata/manifest.avro"), manifest, new() { ["status"] = 1, ["data_file"] = data });
        await File.WriteAllTextAsync(
            directory.File("metadata/v1.metadata.json"),
            """{"format-version":2,"location":"/tables/sales","current-snapshot-id":9,"snapshots":[{"snapshot-id":9,"manifest-list":"/tables/sales/metadata/list.avro"}]}""");
        await Assert.That(await ReadAsync(directory.Path)).IsEqualTo(Content);
    }

    /// <summary>ORC files can be queried.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsOrcFile()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("values.orc");
        await File.WriteAllBytesAsync(path, Convert.FromBase64String(OrcFile));
        await Assert.That(await ReadAsync(path)).IsEqualTo("1;2");
    }

    /// <summary>Writes the shared data file.</summary>
    /// <param name="path">Destination.</param>
    /// <returns>Completion of writing.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task SaveAsync(string path) => ExportFormat.ForPath(path)!.SaveAsync(SessionReader.Rows("id,name", Content), path, CancellationToken.None);

    /// <summary>Writes one Avro record.</summary>
    /// <param name="path">Destination.</param>
    /// <param name="schema">Avro schema.</param>
    /// <param name="record">Values.</param>
    /// <returns>Completion of writing.</returns>
    private static async Task WriteAsync(string path, string schema, Dictionary<string, object?> record)
    {
        await using var stream = File.Create(path);
        var records = new IReadOnlyDictionary<string, object?>[] { record }.ToAsyncEnumerable();
        await AvroFile.WriteAsync(stream, schema, records, AvroCodec.None, 1, CancellationToken.None);
    }

    /// <summary>Opens a source and reads its only relation.</summary>
    /// <param name="path">File or directory.</param>
    /// <returns>Compact row text.</returns>
    private static async Task<string> ReadAsync(string path)
    {
        await using var session = await SourceFactory.OpenPathAsync(path, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(items.Count).IsEqualTo(1);
        return await SessionReader.TextAsync(session, session.SelectSql(items.GetAt(0).Value, int.MaxValue));
    }
}
