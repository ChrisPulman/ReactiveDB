// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reads files from other Parquet writers for every combination of codec, page version and encoding.</summary>
public sealed class ParquetMatrixTests
{
    /// <summary>Data page version 1.</summary>
    private const int First = 1;

    /// <summary>Data page version 2.</summary>
    private const int Second = 2;

    /// <summary>Codec identifiers of the format by file name part.</summary>
    private static readonly Dictionary<string, long> Codecs = new(StringComparer.Ordinal) { ["none"] = 0, ["snappy"] = 1, ["gzip"] = 2, ["brotli"] = 4, ["zstd"] = 6, ["lz4raw"] = 7 };

    /// <summary>Checks every value, null position and nested list, and that each file has the claimed layout.</summary>
    /// <param name="codec">Codec part of the file name.</param>
    /// <param name="page">Data page version.</param>
    /// <returns>Completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task ReadsEveryCombination(
        [Matrix("none", "snappy", "gzip", "brotli", "zstd", "lz4raw")] string codec,
        [Matrix(First, Second)] int page)
    {
        string[] values =
        [
            "PLAIN_bool", "PLAIN_int32", "PLAIN_int64", "PLAIN_float", "PLAIN_double", "PLAIN_text", "PLAIN_fixed",
            "RLE_DICTIONARY_int32", "RLE_DICTIONARY_int64", "RLE_DICTIONARY_float", "RLE_DICTIONARY_double", "RLE_DICTIONARY_text", "RLE_DICTIONARY_fixed",
            "DELTA_BINARY_PACKED_int32", "DELTA_BINARY_PACKED_int64", "DELTA_LENGTH_BYTE_ARRAY_text", "DELTA_BYTE_ARRAY_text", "DELTA_BYTE_ARRAY_fixed",
            "BYTE_STREAM_SPLIT_int32", "BYTE_STREAM_SPLIT_int64", "BYTE_STREAM_SPLIT_float", "BYTE_STREAM_SPLIT_double", "BYTE_STREAM_SPLIT_fixed",
            "RLE_bool",
        ];
        await CheckAsync($"values-{codec}-v{page}.parquet", values, codec, page, true);
    }

    /// <summary>Checks the older dictionary encoding identifier with every codec and page version.</summary>
    /// <param name="codec">Codec part of the file name.</param>
    /// <param name="page">Data page version.</param>
    /// <returns>Completion.</returns>
    [Test]
    [MatrixDataSource]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadsPlainDictionary(
        [Matrix("none", "snappy", "gzip", "brotli", "zstd", "lz4raw")] string codec,
        [Matrix(First, Second)] int page) =>
        CheckAsync(
            $"dictionary-{codec}-v{page}.parquet",
            ["PLAIN_DICTIONARY_int32", "PLAIN_DICTIONARY_text", "PLAIN_DICTIONARY_double"],
            codec,
            page,
            false);

    /// <summary>Reads both layouts of the deprecated LZ4 codec from two different writers.</summary>
    /// <param name="name">File name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("hadoop_lz4_compressed.parquet")]
    [Arguments("non_hadoop_lz4_compressed.parquet")]
    public async Task ReadsLegacyLz4(string name)
    {
        await using var stream = await ParquetMatrixFixtures.OpenAsync(name);
        var rows = await Parquet.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        const long first = 1_593_604_800;
        long[] times = [first, first, first + 1, first + 1];
        string[] texts = ["616263", "646566", "616263", "646566"];
        double[] numbers = [42.0, 7.7, 42.125, 7.7];
        await Assert.That(rows.Length).IsEqualTo(times.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["c0"]).IsEqualTo(times[index]);
            await Assert.That(ParquetMatrixFixtures.Render(rows[index]["c1"])).IsEqualTo($"bytes:{texts[index]}");
            await Assert.That(rows[index]["v11"]).IsEqualTo(numbers[index]);
        }
    }

    /// <summary>Compares ALP columns bit by bit with the PLAIN columns that the same writer stored beside them.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsAlp()
    {
        await using var stream = await ParquetMatrixFixtures.OpenAsync("alp-rowgroups-1-4.zstd.parquet");
        var count = 0;
        var nulls = 0;
        await foreach (var row in Parquet.ReadAsync(stream, CancellationToken.None))
        {
            count++;
            foreach (var type in new[] { "float", "double" })
            {
                var expected = ParquetMatrixFixtures.Render(row[$"{type}_plain"]);
                nulls += expected == "null" ? 1 : 0;
                foreach (var size in new[] { "32", "1024", "4096" })
                {
                    await Assert.That(ParquetMatrixFixtures.Render(row[$"{type}_alp_{size}"])).IsEqualTo(expected);
                }
            }
        }

        const int rows = 2888;
        const int missing = 16;
        await Assert.That(count).IsEqualTo(rows);
        await Assert.That(nulls).IsEqualTo(missing);
    }

    /// <summary>Checks one file against its layout and the computed values.</summary>
    /// <param name="name">File name.</param>
    /// <param name="expected">Scalar column names, each an encoding followed by a source column.</param>
    /// <param name="codec">Codec part of the file name.</param>
    /// <param name="page">Data page version.</param>
    /// <param name="nested">Whether the file has the nested column.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(string name, string[] expected, string codec, int page, bool nested)
    {
        await using var stream = await ParquetMatrixFixtures.OpenAsync(name);
        await CheckLayoutAsync(stream, expected.Length + (nested ? 1 : 0), codec, page);
        var rows = await Parquet.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ParquetMatrixFixtures.Rows);
        foreach (var column in expected)
        {
            var source = ParquetMatrixFixtures.Columns[column[(column.LastIndexOf('_') + 1)..]];
            await Assert.That(string.Join('|', Array.ConvertAll(rows, row => ParquetMatrixFixtures.Render(row[column]))))
                .IsEqualTo(string.Join('|', Array.ConvertAll(source, ParquetMatrixFixtures.Render)));
        }

        if (nested)
        {
            await Assert.That(string.Join('|', Array.ConvertAll(rows, static row => ParquetValueText.Render(row["nested"]))))
                .IsEqualTo(string.Join('|', Array.ConvertAll(ParquetMatrixFixtures.Nested, ParquetValueText.Render)));
        }
    }

    /// <summary>Checks that the file really uses the codec, page version and encodings that its name claims.</summary>
    /// <param name="stream">Fixture.</param>
    /// <param name="columns">Expected column count.</param>
    /// <param name="codec">Codec part of the file name.</param>
    /// <param name="page">Data page version.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckLayoutAsync(MemoryStream stream, int columns, string codec, int page)
    {
        var chunks = await Parquet.ReadColumnMetadataAsync(stream, CancellationToken.None);
        await Assert.That(chunks.Count).IsEqualTo(columns);
        foreach (var chunk in chunks)
        {
            var header = ParquetPageLocation.Read(stream.ToArray(), chunk.DataPageOffset);
            await Assert.That(header.Version).IsEqualTo(page);
            await Assert.That(chunk.Codec).IsEqualTo(Codecs[codec]);
            await Assert.That(header.Encoding).IsEqualTo(chunk.Path[0] == "nested" ? "DELTA_BINARY_PACKED" : chunk.Path[0][..chunk.Path[0].LastIndexOf('_')]);
        }
    }
}
