// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Avro data files discovered through Iceberg manifests.</summary>
public sealed class IcebergAvroDataTests
{
    /// <summary>Deliberately misleading data path extension.</summary>
    private const string DataPath = "data.parquet";

    /// <summary>Data value field.</summary>
    private const string Value = "v";

    /// <summary>Number of rows in a two-block fixture.</summary>
    private const int RowCount = 2;

    /// <summary>Reads each codec using the case-insensitive manifest format rather than the path extension.</summary>
    /// <param name="codec">Avro block codec.</param>
    /// <param name="format">Manifest format spelling.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroCodec.None, "AVRO")]
    [Arguments(AvroCodec.Deflate, "avro")]
    [Arguments(AvroCodec.Snappy, "AvRo")]
    [Arguments(AvroCodec.Zstandard, "aVrO")]
    public async Task ReadsAllCodecsAcrossBlocks(AvroCodec codec, string format)
    {
        var payload = await IcebergMixedFixture.AvroAsync(codec);
        var files = await IcebergMixedFixture.FilesAsync((DataPath, format, payload, RowCount));
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var descriptors = await IcebergTable.ReadDataFilesAsync(IcebergMixedFixture.Snapshot, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(descriptors.Length).IsEqualTo(1);
        await Assert.That(descriptors[0].Path).IsEqualTo(DataPath);
        await Assert.That(descriptors[0].Format).IsEqualTo(IcebergFileFormat.Avro);
        await Assert.That(descriptors[0].RecordCount).IsEqualTo((long)RowCount);

        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][Value]).IsEqualTo(1);
        await Assert.That(rows[1][Value]).IsEqualTo(RowCount);
        await Assert.That(rows[0][Value] is int).IsTrue();
        await Assert.That(rows[1][Value] is int).IsTrue();
    }

    /// <summary>Avro logical annotations are applied while reading Iceberg data files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsLogicalDate()
    {
        const int epochYear = 1970;
        const string day = "day";
        const string schema = """{"type":"record","name":"Data","fields":[{"name":"v","type":"int"},{"name":"day","type":{"type":"int","logicalType":"date"}}]}""";
        IReadOnlyDictionary<string, object?>[] input =
        [
            new Dictionary<string, object?> { [Value] = 1, [day] = 0 },
            new Dictionary<string, object?> { [Value] = RowCount, [day] = 1 },
        ];
        await using var data = new MemoryStream();
        await AvroFile.WriteAsync(data, schema, input.ToAsyncEnumerable(), AvroCodec.None, 1, CancellationToken.None);
        var files = await IcebergMixedFixture.FilesAsync((DataPath, "AVRO", data.ToArray(), RowCount));
        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][Value]).IsEqualTo(1);
        await Assert.That(rows[0][day]).IsEqualTo(new DateOnly(epochYear, 1, 1));
        await Assert.That(rows[1][Value]).IsEqualTo(RowCount);
        await Assert.That(rows[1][day]).IsEqualTo(new DateOnly(epochYear, 1, RowCount));
    }
}
