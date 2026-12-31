// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks public page controls and COPY option validation.</summary>
public sealed class ParquetWriterControlsTests
{
    /// <summary>Data page version two.</summary>
    private const int VersionTwo = 2;

    /// <summary>Version two page kind.</summary>
    private const int VersionTwoKind = 3;

    /// <summary>Version one data header field.</summary>
    private const int VersionOneHeader = 5;

    /// <summary>Version two data header field.</summary>
    private const int VersionTwoHeader = 8;

    /// <summary>Largest Gzip level.</summary>
    private const int GzipMaximum = 9;

    /// <summary>Version 2 pages exceed the soft target to preserve repeated row boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesVersion2RowBoundaries()
    {
        const int width = 100;
        const int count = 3;
        const int rowCount = 20;
        const int rowField = 3;
        const int repetitionField = 6;
        const int storedSizeField = 3;
        var items = new object?[count];
        Array.Fill(items, new string('v', width));
        ParquetField[] fields = [ParquetField.List(ParquetSplitFixture.Column, ParquetField.Scalar(ParquetSplitFixture.Element, typeof(string)))];
        var values = new object?[rowCount];
        Array.Fill(values, items);
        var rows = ParquetSplitFixture.Rows(values);
        var expected = await ParquetSplitFixture.WriteAsync(fields, rows, new(), ParquetSplitFixture.Small);
        var actual = await ParquetSplitFixture.WriteAsync(fields, rows, new() { PageVersion = VersionTwo }, ParquetSplitFixture.Small);
        await Assert.That(string.Join('\n', await ParquetSplitFixture.TextAsync(actual))).IsEqualTo(string.Join('\n', await ParquetSplitFixture.TextAsync(expected)));
        var chunk = (await ParquetSplitFixture.ChunksAsync(actual))[0];
        var offset = (int)chunk.DataPageOffset;
        var end = offset + (int)chunk.CompressedSize;
        var pages = 0;
        while (offset < end)
        {
            var header = ParquetCompact.Read(actual, ref offset);
            var data = (Dictionary<int, object>)header[VersionTwoHeader];
            await Assert.That((int)data[rowField]).IsEqualTo(1);
            await Assert.That((int)data[1]).IsEqualTo(count);
            var repetitionBytes = (int)data[repetitionField];
            var repetitions = ParquetRle.Decode(actual.AsSpan(offset, repetitionBytes).ToArray(), 1, count);
            await Assert.That(repetitions[0]).IsEqualTo(0U);
            offset += (int)header[storedSizeField];
            pages++;
        }

        await Assert.That(pages).IsEqualTo(rowCount);
    }

    /// <summary>A version 2 repeated row above the hard page bound fails explicitly.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOversizedVersion2Row()
    {
        const int width = 100;
        const int count = 40;
        var items = new object?[count];
        Array.Fill(items, new string('v', width));
        ParquetField[] fields = [ParquetField.List(ParquetSplitFixture.Column, ParquetField.Scalar(ParquetSplitFixture.Element, typeof(string)))];
        await Assert.That(async () => await ParquetSplitFixture.WriteAsync(
            fields,
            ParquetSplitFixture.Rows(items, null),
            new() { PageVersion = VersionTwo },
            ParquetSplitFixture.Small)).Throws<ArgumentException>();
    }

    /// <summary>Both page versions preserve every physical and nested type under every codec.</summary>
    /// <param name="codec">Selected codec.</param>
    /// <param name="version">Data page version.</param>
    /// <param name="dictionary">Whether strings use dictionaries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task RoundTripsPageVersions(
        [Matrix(
            ParquetCompression.Uncompressed,
            ParquetCompression.Snappy,
            ParquetCompression.Gzip,
            ParquetCompression.Brotli,
            ParquetCompression.Zstandard,
            ParquetCompression.Lz4Raw)] ParquetCompression codec,
        [Matrix(1, 2)] int version,
        [Matrix(false, true)] bool dictionary)
    {
        const int target = 128;
        var options = new ParquetWriteOptions { Compression = codec, PageVersion = version, PageSize = target, DictionaryEncoding = dictionary, WritePageChecksums = true };
        var fields = ParquetSplitFixture.MixedFields();
        var rows = ParquetSplitFixture.MixedRows();
        var expected = await ParquetSplitFixture.WriteAsync(fields, rows, new(), ParquetWriteLimits.Default);
        var actual = await ParquetSplitFixture.WriteAsync(fields, rows, options, ParquetWriteLimits.Default);
        await Assert.That(string.Join('\n', await ParquetSplitFixture.TextAsync(actual))).IsEqualTo(string.Join('\n', await ParquetSplitFixture.TextAsync(expected)));
        var chunks = await ParquetSplitFixture.ChunksAsync(actual);
        var offset = (int)chunks[0].DataPageOffset;
        var header = ParquetCompact.Read(actual, ref offset);
        await Assert.That((int)header[1]).IsEqualTo(version == 1 ? 0 : VersionTwoKind);
        const int countField = 1;
        var data = (Dictionary<int, object>)header[version == 1 ? VersionOneHeader : VersionTwoHeader];
        await Assert.That((int)data[countField]).IsLessThan(rows.Length);
    }

    /// <summary>Explicit codec levels roundtrip at both supported endpoints and with version 2 pages.</summary>
    /// <param name="codec">Codec.</param>
    /// <param name="level">Level.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ParquetCompression.Gzip, 0)]
    [Arguments(ParquetCompression.Gzip, 9)]
    [Arguments(ParquetCompression.Brotli, 0)]
    [Arguments(ParquetCompression.Brotli, 11)]
    [Arguments(ParquetCompression.Zstandard, 1)]
    [Arguments(ParquetCompression.Zstandard, 22)]
    public async Task RoundTripsCompressionLevels(ParquetCompression codec, int level)
    {
        var options = new ParquetWriteOptions { Compression = codec, CompressionLevel = level, PageVersion = VersionTwo, DictionaryEncoding = true };
        ParquetField[] fields = [ParquetField.Scalar(ParquetSplitFixture.Column, typeof(string))];
        var rows = ParquetSplitFixture.Rows("repeat", null, string.Empty, "repeat");
        var file = await ParquetSplitFixture.WriteAsync(fields, rows, options, ParquetWriteLimits.Default);
        await Assert.That(string.Join(',', await ParquetSplitFixture.TextAsync(file))).IsEqualTo("{body:repeat},{body:null},{body:},{body:repeat}");
    }

    /// <summary>Version 2 pages retain encrypted module identities, levels and checksums.</summary>
    /// <param name="algorithm">Encryption algorithm.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ParquetEncryptionAlgorithm.AesGcmV1)]
    [Arguments(ParquetEncryptionAlgorithm.AesGcmCtrV1)]
    public async Task RoundTripsEncryptedVersion2(ParquetEncryptionAlgorithm algorithm)
    {
        const int target = 128;
        var options = new ParquetWriteOptions
        {
            PageVersion = VersionTwo,
            PageSize = target,
            Compression = ParquetCompression.Gzip,
            CompressionLevel = GzipMaximum,
            DictionaryEncoding = true,
            WritePageChecksums = true,
            Encryption = new() { KeyResolver = static _ => "0123456789abcdef"u8.ToArray(), Algorithm = algorithm },
        };
        var fields = ParquetSplitFixture.MixedFields();
        var rows = ParquetSplitFixture.MixedRows();
        var expected = await ParquetSplitFixture.WriteAsync(fields, rows, new(), ParquetWriteLimits.Default);
        var actual = await ParquetSplitFixture.WriteAsync(fields, rows, options, ParquetWriteLimits.Default);
        var credentials = new ParquetEncryptionReadOptions { KeyResolver = static _ => "0123456789abcdef"u8.ToArray(), ExpectedFileSha256 = System.Security.Cryptography.SHA256.HashData(actual) };
        await using var input = new MemoryStream(actual);
        var schema = await Parquet.ReadSchemaAsync(input, credentials, CancellationToken.None);
        await Assert.That(schema[1].Name).IsEqualTo(fields[0].Name);
        var decoded = await Parquet.ReadEncryptedAsync(input, credentials, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join('\n', ParquetValueText.RenderAll(decoded))).IsEqualTo(string.Join('\n', await ParquetSplitFixture.TextAsync(expected)));
    }

    /// <summary>Invalid settings fail synchronously before any output.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidBeforeOutput()
    {
        const int tooLarge = 33_554_433;
        const int invalidVersion = 3;
        const int invalidGzip = 10;
        const int invalidBrotli = 12;
        const int invalidZstandard = 23;
        ParquetWriteOptions[] options =
        [
            new() { PageSize = 0 }, new() { PageSize = -1 }, new() { PageSize = tooLarge },
            new() { PageVersion = 0 }, new() { PageVersion = invalidVersion },
            new() { CompressionLevel = 1 }, new() { Compression = ParquetCompression.Snappy, CompressionLevel = 1 },
            new() { Compression = ParquetCompression.Lz4Raw, CompressionLevel = 1 },
            new() { Compression = ParquetCompression.Gzip, CompressionLevel = -1 }, new() { Compression = ParquetCompression.Gzip, CompressionLevel = invalidGzip },
            new() { Compression = ParquetCompression.Brotli, CompressionLevel = -1 }, new() { Compression = ParquetCompression.Brotli, CompressionLevel = invalidBrotli },
            new() { Compression = ParquetCompression.Zstandard, CompressionLevel = 0 }, new() { Compression = ParquetCompression.Zstandard, CompressionLevel = invalidZstandard },
        ];
        await using var destination = new MemoryStream();
        foreach (var option in options)
        {
            await Assert.That(async () => await Parquet.WriteAsync(
                ParquetSplitFixture.Rows().ToAsyncEnumerable(),
                new Dictionary<string, Type> { [ParquetSplitFixture.Column] = typeof(string) },
                destination,
                option,
                CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(destination.Length).IsEqualTo(0L);
        }
    }

    /// <summary>COPY accepts and validates the same settings before publication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParsesCopyControls()
    {
        const int target = 512;
        var parsed = SqlTransferOptions.Parse("FORMAT parquet, COMPRESSION gzip, COMPRESSION_LEVEL 9, PAGE_SIZE 512, PAGE_VERSION 2", "out.parquet", SqlTransferOptions.CopyTo);
        await Assert.That(parsed.ParquetPages.PageSize).IsEqualTo(target);
        await Assert.That(parsed.ParquetPages.PageVersion).IsEqualTo(VersionTwo);
        await Assert.That(parsed.ParquetPages.CompressionLevel).IsEqualTo(GzipMaximum);
        string[] invalid =
        [
            "FORMAT csv, PAGE_SIZE 512", "FORMAT parquet, PAGE_VERSION 3", "FORMAT parquet, PAGE_SIZE 0",
            "FORMAT parquet, PAGE_SIZE invalid", "FORMAT parquet, COMPRESSION snappy, COMPRESSION_LEVEL 1",
            "FORMAT parquet, COMPRESSION gzip, COMPRESSION_LEVEL 10",
        ];
        foreach (var text in invalid)
        {
            await Assert.That(() => SqlTransferOptions.Parse(text, "out.parquet", SqlTransferOptions.CopyTo)).Throws<FormatException>();
        }
    }

    /// <summary>COPY forwards page controls to the writer and its output remains readable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CopyWritesVersion2()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, label VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, 'text'), (2, NULL), (3, '')");
        const long count = 3;
        await Assert.That(await root.ExecuteAsync(
            "COPY src TO 'controls.parquet' (FORMAT parquet, COMPRESSION gzip, COMPRESSION_LEVEL 9, PAGE_SIZE 1, PAGE_VERSION 2)")).IsEqualTo(count);
        var file = await File.ReadAllBytesAsync(root.Combine("controls.parquet"));
        var chunks = await ParquetSplitFixture.ChunksAsync(file);
        var offset = (int)chunks[0].DataPageOffset;
        var header = ParquetCompact.Read(file, ref offset);
        await Assert.That((int)header[1]).IsEqualTo(VersionTwoKind);
        _ = await root.ExecuteAsync("CREATE TABLE dst (id INTEGER, label VARCHAR)");
        await Assert.That(await root.ExecuteAsync("COPY dst FROM 'controls.parquet'")).IsEqualTo(count);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM dst ORDER BY id"))
            .IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM src ORDER BY id"));
    }
}
