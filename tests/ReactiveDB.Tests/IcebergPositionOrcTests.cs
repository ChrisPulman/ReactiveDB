// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Avro position deletes against actual ORC data rows.</summary>
public sealed class IcebergPositionOrcTests
{
    /// <summary>Data sequence.</summary>
    private const long DataSequence = 2;

    /// <summary>Data resolver key targeted by position deletes.</summary>
    private const string DataPath = "data";

    /// <summary>Number of encoded ORC rows.</summary>
    private const int RowCount = 2;

    /// <summary>Deletes either ORC row using its zero-based physical position.</summary>
    /// <param name="position">Physical row position to remove.</param>
    /// <param name="expected">Value of the surviving row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0L, 2)]
    [Arguments(1L, 1)]
    public async Task AppliesAvroPositionDeletes(long position, int expected)
    {
        var files = await CreateAsync(position, DataSequence);
        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(expected);
    }

    /// <summary>An older Avro position delete leaves newer ORC data intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresOlderPositionDelete()
    {
        var files = await CreateAsync(0, 1);
        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["v"]).IsEqualTo(1);
        await Assert.That(rows[1]["v"]).IsEqualTo(RowCount);
    }

    /// <summary>Replaces the Avro data fixture with an ORC file and matching manifest entry.</summary>
    /// <param name="position">Physical row position referenced by the delete file.</param>
    /// <param name="deleteSequence">Delete manifest sequence number.</param>
    /// <returns>Encoded snapshot files.</returns>
    private static async Task<Dictionary<string, byte[]>> CreateAsync(long position, long deleteSequence)
    {
        const string schema = """{"type":"record","name":"manifest_entry","fields":[{"name":"status","type":"int"},{"name":"sequence_number","type":"long"},{"name":"data_file","type":{"type":"record","name":"data_file","fields":[{"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}""";
        var files = await IcebergPositionFixture.CreateAsync(deleteSequence: deleteSequence, position: position);
        var payload = IcebergOrcFixture.Data();
        IReadOnlyDictionary<string, object?>[] entries =
        [
            new Dictionary<string, object?>
            {
                ["status"] = 1,
                ["sequence_number"] = DataSequence,
                ["data_file"] = new Dictionary<string, object?>
                {
                    ["content"] = 0,
                    ["file_path"] = DataPath,
                    ["file_format"] = "ORC",
                    ["record_count"] = (long)RowCount,
                    ["file_size_in_bytes"] = (long)payload.Length,
                },
            },
        ];
        await using var manifest = new MemoryStream();
        await AvroFile.WriteAsync(manifest, schema, entries.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        files["records"] = manifest.ToArray();
        files[DataPath] = payload;
        return files;
    }
}
