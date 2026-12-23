// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks data-file descriptors discovered from real Avro manifests.</summary>
public sealed class IcebergFormatDescriptorTests
{
    /// <summary>Parquet manifest entry with a misleading extension.</summary>
    private const string ParquetPath = "data/first.avro";

    /// <summary>Avro manifest entry with a misleading extension.</summary>
    private const string AvroPath = "data/second.orc";

    /// <summary>ORC manifest entry with a misleading extension.</summary>
    private const string OrcPath = "data/third.parquet";

    /// <summary>Parquet record count.</summary>
    private const long ParquetCount = 11;

    /// <summary>Avro record count.</summary>
    private const long AvroCount = 22;

    /// <summary>ORC record count.</summary>
    private const long OrcCount = 33;

    /// <summary>Number of discovered descriptors.</summary>
    private const int DescriptorCount = 3;

    /// <summary>Number of manifest files opened by discovery.</summary>
    private const int ManifestFiles = 2;

    /// <summary>Reads format and size from manifests without opening any data payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DiscoversFormatsAndSizesWithoutReadingData()
    {
        byte[] parquet = [1, 2, 3];
        byte[] avro = [4, 5, 6, 7, 8];
        byte[] orc = [9, 10, 11, 12, 13, 14, 15, 16];
        var files = await IcebergMixedFixture.FilesAsync(
            (ParquetPath, "pArQuEt", parquet, ParquetCount),
            (AvroPath, "aVrO", avro, AvroCount),
            (OrcPath, "oRc", orc, OrcCount));
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(path);
            if (path is ParquetPath or AvroPath or OrcPath)
            {
                throw new InvalidOperationException("Discovery must not open a data file.");
            }

            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var descriptors = await IcebergTable.ReadDataFilesAsync(IcebergMixedFixture.Snapshot, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(descriptors.Length).IsEqualTo(DescriptorCount);
        await CheckDescriptorAsync(descriptors[0], ParquetPath, IcebergFileFormat.Parquet, ParquetCount, parquet.Length);
        await CheckDescriptorAsync(descriptors[1], AvroPath, IcebergFileFormat.Avro, AvroCount, avro.Length);
        await CheckDescriptorAsync(descriptors[2], OrcPath, IcebergFileFormat.Orc, OrcCount, orc.Length);
        await Assert.That(opened.Count).IsEqualTo(ManifestFiles);
    }

    /// <summary>Old direct descriptor construction defaults to Parquet.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultDescriptorFormat()
    {
        var descriptor = new IcebergDataFile(ParquetPath, ParquetCount, 1);
        await Assert.That(descriptor.Format).IsEqualTo(IcebergFileFormat.Parquet);
    }

    /// <summary>Checks the physical descriptor fields.</summary>
    /// <param name="file">Discovered descriptor.</param>
    /// <param name="path">Expected path.</param>
    /// <param name="format">Expected declared file format.</param>
    /// <param name="count">Expected record count.</param>
    /// <param name="size">Expected byte length.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckDescriptorAsync(IcebergDataFile file, string path, IcebergFileFormat format, long count, long size)
    {
        await Assert.That(file.Path).IsEqualTo(path);
        await Assert.That(file.Format).IsEqualTo(format);
        await Assert.That(file.RecordCount).IsEqualTo(count);
        await Assert.That(file.FileSize).IsEqualTo(size);
    }
}
