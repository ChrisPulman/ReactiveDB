// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Damages single pages of independent files and requires the same failure on every read.</summary>
public sealed class ParquetMatrixFailureTests
{
    /// <summary>Overwrites an index, a level run or a delta header with invalid bytes.</summary>
    /// <param name="column">Damaged column.</param>
    /// <param name="page">Data page version.</param>
    /// <param name="levels">Whether to damage the levels instead of the values.</param>
    /// <param name="skip">Bytes to keep before the damage.</param>
    /// <param name="length">Number of damaged bytes.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("RLE_DICTIONARY_int32", 1, false, 2, 6)]
    [Arguments("RLE_DICTIONARY_int32", 2, false, 2, 6)]
    [Arguments("RLE_DICTIONARY_text", 1, false, 2, 6)]
    [Arguments("RLE_DICTIONARY_text", 2, false, 2, 6)]
    [Arguments("PLAIN_int32", 1, true, 0, 6)]
    [Arguments("PLAIN_int32", 2, true, 0, 6)]
    [Arguments("DELTA_BINARY_PACKED_int64", 1, false, 0, 10)]
    [Arguments("DELTA_BINARY_PACKED_int64", 2, false, 0, 10)]
    [Arguments("DELTA_LENGTH_BYTE_ARRAY_text", 1, false, 0, 10)]
    [Arguments("DELTA_BYTE_ARRAY_text", 2, false, 0, 10)]
    [Arguments("RLE_bool", 1, false, 4, 6)]
    [Arguments("RLE_bool", 2, false, 4, 6)]
    public async Task RejectsDamagedPage(string column, int page, bool levels, int skip, int length)
    {
        await using var source = await ParquetMatrixFixtures.OpenAsync($"values-none-v{page}.parquet");
        var chunk = await ParquetPageLocation.FindAsync(source, column);
        var file = source.ToArray();
        var location = ParquetPageLocation.Read(file, chunk.DataPageOffset);
        file.AsSpan((levels ? location.Levels : location.Values) + skip, length).Fill(byte.MaxValue);
        var first = await FailAsync(file);
        await Assert.That(await FailAsync(file)).IsEqualTo(first);
    }

    /// <summary>Cuts a compressed page at every codec and requires a format error.</summary>
    /// <param name="codec">Codec part of the file name.</param>
    /// <param name="page">Data page version.</param>
    /// <returns>Completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task RejectsDamagedCompression(
        [Matrix("snappy", "gzip", "brotli", "zstd", "lz4raw")] string codec,
        [Matrix(1, 2)] int page)
    {
        await using var source = await ParquetMatrixFixtures.OpenAsync($"values-{codec}-v{page}.parquet");
        var chunk = await ParquetPageLocation.FindAsync(source, "PLAIN_text");
        var file = source.ToArray();
        var offset = (int)chunk.DataPageOffset;
        _ = ParquetCompact.Read(file, ref offset);
        file.AsSpan(offset, (int)(chunk.DataPageOffset + chunk.CompressedSize) - offset).Fill(byte.MaxValue);
        await Assert.That(await FailAsync(file)).IsNotEmpty();
    }

    /// <summary>Reads a damaged file to its failure.</summary>
    /// <param name="file">File bytes.</param>
    /// <returns>Failure message.</returns>
    private static async Task<string> FailAsync(byte[] file)
    {
        await using var stream = new MemoryStream(file);
        var error = await Assert.That(async () => await Parquet.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        return error!.Message;
    }
}
