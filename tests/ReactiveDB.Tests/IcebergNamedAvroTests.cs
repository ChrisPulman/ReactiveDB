// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks named Avro types through built-in Iceberg manifest decoding.</summary>
public sealed class IcebergNamedAvroTests
{
    /// <summary>Consumes manifest-list fields that reuse a previously declared named record.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsManifestListWithReusedNamedRecord()
    {
        const long SecondCount = 2L;
        const long RecordCount = 3L;
        const long FileSize = 42L;
        const string listSchema = """
            {"type":"record","name":"manifest_list","namespace":"iceberg","fields":[
              {"name":"manifest_path","type":"string"},
              {"name":"first_summary","type":{"type":"record","name":"summary","fields":[{"name":"count","type":"long"}]}},
              {"name":"second_summary","type":"summary"}]}
            """;
        const string manifestSchema = """
            {"type":"record","name":"entry","fields":[
              {"name":"status","type":"int"},
              {"name":"data_file","type":{"type":"record","name":"file","fields":[
                {"name":"file_path","type":"string"},{"name":"file_format","type":"string"},
                {"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}
            """;
        IReadOnlyDictionary<string, object?>[] listRows = [new Dictionary<string, object?>
        {
            ["manifest_path"] = "manifest",
            ["first_summary"] = new Dictionary<string, object?> { ["count"] = 1L },
            ["second_summary"] = new Dictionary<string, object?> { ["count"] = SecondCount },
        }];
        IReadOnlyDictionary<string, object?>[] manifestRows = [new Dictionary<string, object?>
        {
            ["status"] = 0,
            ["data_file"] = new Dictionary<string, object?> { ["file_path"] = "data.parquet", ["file_format"] = "PARQUET", ["record_count"] = RecordCount, ["file_size_in_bytes"] = FileSize },
        }];
        await using var list = new MemoryStream();
        await using var manifest = new MemoryStream();
        await AvroFile.WriteAsync(list, listSchema, listRows.ToAsyncEnumerable(), cancellationToken: CancellationToken.None);
        await AvroFile.WriteAsync(manifest, manifestSchema, manifestRows.ToAsyncEnumerable(), cancellationToken: CancellationToken.None);
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            return ValueTask.FromResult<Stream>(new MemoryStream(path == "list" ? list.ToArray() : manifest.ToArray(), false));
        }

        var files = await IcebergTable.ReadDataFilesAsync(new(1, "list", null), Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(files.Length).IsEqualTo(1);
        await Assert.That(files[0].Path).IsEqualTo("data.parquet");
        await Assert.That(files[0].RecordCount).IsEqualTo(RecordCount);
        await Assert.That(string.Join(",", opened)).IsEqualTo("list,manifest");
    }
}
