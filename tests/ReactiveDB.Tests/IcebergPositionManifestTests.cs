// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Rejects malformed live entries in position-delete manifests.</summary>
public sealed class IcebergPositionManifestTests
{
    /// <summary>Rejects malformed delete entries before returning snapshot rows.</summary>
    /// <param name="defect">The malformed field or sequence case.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("missing-data-file")]
    [Arguments("primitive-data-file")]
    [Arguments("missing-content")]
    [Arguments("primitive-partition")]
    [Arguments("existing-with-null-sequence")]
    public async Task RejectsMalformedDeleteEntry(string defect)
    {
        var files = await IcebergPositionFixture.CreateAsync();
        files["deletes"] = await MalformedManifestAsync(defect, files["positions"].Length);

        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }

    /// <summary>Encodes a delete manifest with the specified malformed entry.</summary>
    /// <param name="defect">The malformed field or sequence case.</param>
    /// <param name="length">Delete file length.</param>
    /// <returns>Avro container bytes.</returns>
    private static async Task<byte[]> MalformedManifestAsync(string defect, int length)
    {
        const string recordFields = """{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}""";
        var contentField = defect == "missing-content" ? string.Empty : """{"name":"content","type":"int"},""";
        var partitionField = defect == "primitive-partition"
            ? """{"name":"partition","type":"string"},"""
            : """{"name":"partition","type":{"type":"record","name":"partition","fields":[]}},""";
        var fileField = defect switch
        {
            "missing-data-file" => string.Empty,
            "primitive-data-file" => """,{"name":"data_file","type":"string"}""",
            _ => $$$""",{"name":"data_file","type":{"type":"record","name":"data_file","fields":[{{{contentField}}}{{{partitionField}}}{{{recordFields}}}]}}""",
        };
        var schema = $$"""{"type":"record","name":"manifest_entry","fields":[{"name":"status","type":"int"},{"name":"sequence_number","type":["null","long"]}{{fileField}}]}""";
        var file = new Dictionary<string, object?>
        {
            ["content"] = 1,
            ["partition"] = defect == "primitive-partition" ? "invalid" : new Dictionary<string, object?>(),
            ["file_path"] = "positions",
            ["file_format"] = "AVRO",
            ["record_count"] = 1L,
            ["file_size_in_bytes"] = (long)length,
        };
        if (defect == "missing-content")
        {
            _ = file.Remove("content");
        }

        var entry = new Dictionary<string, object?> { ["status"] = defect == "existing-with-null-sequence" ? 0 : 1, ["sequence_number"] = null };
        if (defect != "missing-data-file")
        {
            entry["data_file"] = defect == "primitive-data-file" ? "invalid" : file;
        }

        IReadOnlyDictionary<string, object?>[] rows = [entry];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return stream.ToArray();
    }
}
