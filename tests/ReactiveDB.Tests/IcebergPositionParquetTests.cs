// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks position deletes stored alongside Parquet data.</summary>
public sealed class IcebergPositionParquetTests
{
    /// <summary>Data file resolver path.</summary>
    private const string DataPath = "data";

    /// <summary>Position file resolver path.</summary>
    private const string PositionsPath = "positions";

    /// <summary>Data value field.</summary>
    private const string ValueField = "v";

    /// <summary>Deleted file path field.</summary>
    private const string PathField = "file_path";

    /// <summary>Deleted position field.</summary>
    private const string PositionField = "pos";

    /// <summary>Optional delete field.</summary>
    private const string ExtraField = "extra";

    /// <summary>Applies several zero-based positions and permits extra delete columns.</summary>
    /// <param name="extraColumn">Whether the delete file contains an additional column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AppliesParquetPositions(bool extraColumn)
    {
        const int count = 5;
        const long deletedCount = 2;
        const long firstPosition = 1;
        const long secondPosition = 3;
        const int dataContent = 0;
        const int positionContent = 1;
        var files = await IcebergPositionFixture.CreateAsync();
        var dataRows = new IReadOnlyDictionary<string, object?>[count];
        for (var value = 0; value < count; value++)
        {
            dataRows[value] = new Dictionary<string, object?> { [ValueField] = value };
        }

        Dictionary<string, object?>[] deleteRows =
        [
            new() { [PathField] = DataPath, [PositionField] = firstPosition },
            new() { [PathField] = DataPath, [PositionField] = secondPosition },
        ];
        await using var data = new MemoryStream();
        await using var positions = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(dataRows.ToAsyncEnumerable(), [ParquetField.Scalar(ValueField, typeof(int))], data, CancellationToken.None);
        var fields = new List<ParquetField>
        {
            ParquetField.Scalar(PathField, typeof(string)),
            ParquetField.Scalar(PositionField, typeof(long)),
        };
        if (extraColumn)
        {
            fields.Add(ParquetField.Scalar(ExtraField, typeof(string)));
            foreach (var row in deleteRows)
            {
                row[ExtraField] = "ignored";
            }
        }

        _ = await Parquet.WriteFieldsAsync(deleteRows.ToAsyncEnumerable(), fields, positions, CancellationToken.None);
        files[DataPath] = data.ToArray();
        files[PositionsPath] = positions.ToArray();
        files["records"] = await ManifestAsync(DataPath, files[DataPath], dataContent, count);
        files["deletes"] = await ManifestAsync(PositionsPath, files[PositionsPath], positionContent, deletedCount);
        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        var values = new List<object?>();
        foreach (var row in rows)
        {
            values.Add(row[ValueField]);
        }

        await Assert.That(string.Join(",", values)).IsEqualTo("0,2,4");
    }

    /// <summary>Creates a manifest entry referring to a Parquet file.</summary>
    /// <param name="path">Resolver path.</param>
    /// <param name="payload">Encoded file contents.</param>
    /// <param name="content">Iceberg content kind.</param>
    /// <param name="count">File record count.</param>
    /// <returns>The encoded manifest.</returns>
    private static async Task<byte[]> ManifestAsync(string path, byte[] payload, int content, long count)
    {
        const int addedStatus = 1;
        const long sequenceNumber = 2;
        const string schema = """{"type":"record","name":"entry","fields":[{"name":"status","type":"int"},{"name":"sequence_number","type":"long"},{"name":"data_file","type":{"type":"record","name":"file","fields":[{"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}""";
        IReadOnlyDictionary<string, object?>[] entries =
        [
            new Dictionary<string, object?>
            {
                ["status"] = addedStatus,
                ["sequence_number"] = sequenceNumber,
                ["data_file"] = new Dictionary<string, object?>
                {
                    ["content"] = content,
                    [PathField] = path,
                    ["file_format"] = "PARQUET",
                    ["record_count"] = count,
                    ["file_size_in_bytes"] = (long)payload.Length,
                },
            },
        ];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, entries.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return stream.ToArray();
    }
}
