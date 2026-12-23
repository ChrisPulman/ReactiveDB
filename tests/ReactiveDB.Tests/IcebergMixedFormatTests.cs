// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mixed Iceberg data formats and manifest ordering.</summary>
public sealed class IcebergMixedFormatTests
{
    /// <summary>Avro content with a misleading ORC extension.</summary>
    private const string AvroPath = "first.orc";

    /// <summary>ORC content with a misleading Parquet extension.</summary>
    private const string OrcPath = "second.parquet";

    /// <summary>Parquet content with a misleading Avro extension.</summary>
    private const string ParquetPath = "third.avro";

    /// <summary>Uses case-insensitive manifest format values and preserves file and row order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsMixedFormatsInManifestOrder()
    {
        const int fileCount = 3;
        const int lastIndex = fileCount - 1;
        const long rowCount = 2;
        var avro = await IcebergMixedFixture.AvroAsync(AvroCodec.None);
        var parquet = await IcebergMixedFixture.ParquetAsync();
        var files = await IcebergMixedFixture.FilesAsync(
            (AvroPath, "aVrO", avro, rowCount),
            (OrcPath, "oRc", IcebergOrcFixture.Data(), rowCount),
            (ParquetPath, "pArQuEt", parquet, rowCount));
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (path is AvroPath or OrcPath or ParquetPath)
            {
                opened.Add(path);
            }

            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var descriptors = await IcebergTable.ReadDataFilesAsync(IcebergMixedFixture.Snapshot, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(descriptors.Length).IsEqualTo(fileCount);
        await Assert.That(descriptors[0].Format).IsEqualTo(IcebergFileFormat.Avro);
        await Assert.That(descriptors[1].Format).IsEqualTo(IcebergFileFormat.Orc);
        await Assert.That(descriptors[lastIndex].Format).IsEqualTo(IcebergFileFormat.Parquet);
        var rows = new List<string>();
        await foreach (var row in IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Resolve, CancellationToken.None))
        {
            rows.Add($"{opened[^1]}:{row["v"]}");
        }

        await Assert.That(string.Join(",", opened)).IsEqualTo($"{AvroPath},{OrcPath},{ParquetPath}");
        await Assert.That(string.Join(",", rows)).IsEqualTo($"{AvroPath}:1,{AvroPath}:2,{OrcPath}:1,{OrcPath}:2,{ParquetPath}:1,{ParquetPath}:2");
    }
}
