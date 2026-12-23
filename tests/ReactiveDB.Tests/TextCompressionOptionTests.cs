// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks text compression and decoded-byte options in transfer parsing.</summary>
public sealed class TextCompressionOptionTests
{
    /// <summary>CSV input path.</summary>
    private const string CsvPath = "input.csv";

    /// <summary>Parquet input path.</summary>
    private const string ParquetPath = "input.parquet";

    /// <summary>Default maximum decoded input size.</summary>
    private const long DefaultLimit = 1024L * 1024 * 1024;

    /// <summary>Resolves explicit codecs for both text formats and transfer directions.</summary>
    /// <param name="format">Text format name.</param>
    /// <param name="codec">Codec option value.</param>
    /// <param name="expected">Expected codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("csv", "gzip", ParquetCompression.Gzip)]
    [Arguments("csv", "ZSTD", ParquetCompression.Zstandard)]
    [Arguments("json", "Zstandard", ParquetCompression.Zstandard)]
    [Arguments("json", "NONE", ParquetCompression.Uncompressed)]
    [Arguments("csv", "uncompressed", ParquetCompression.Uncompressed)]
    public async Task TextCodecs(string format, string codec, ParquetCompression expected)
    {
        var text = $"FORMAT {format}, COMPRESSION '{codec}'";
        var input = SqlTransferOptions.Parse(text, null, SqlTransferOptions.CopyFrom);
        var output = SqlTransferOptions.Parse(text, null, SqlTransferOptions.CopyTo);
        await Assert.That(input.TextCompression).IsEqualTo(expected);
        await Assert.That(output.TextCompression).IsEqualTo(expected);
        await Assert.That(input.MaxDecodedBytes).IsEqualTo(DefaultLimit);
    }

    /// <summary>Automatic and omitted codecs defer resolution to the path.</summary>
    /// <param name="text">Input options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("COMPRESSION auto")]
    [Arguments("compression 'AuTo'")]
    public async Task AutoCodec(string text)
    {
        var options = SqlTransferOptions.Parse(text, CsvPath, SqlTransferOptions.CopyFrom);
        await Assert.That(options.TextCompression).IsNull();
        await Assert.That(options.Format).IsEqualTo(SqlTransferFormat.Csv);
    }

    /// <summary>Infers the underlying format independently for each compressed input path.</summary>
    /// <param name="path">Compressed path.</param>
    /// <param name="format">Expected text format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("data.csv.gz", "Csv")]
    [Arguments("data.JSONL.ZST", "Json")]
    [Arguments("data.ndjson.zstd", "Json")]
    public async Task InfersCompressedFormat(string path, string format)
    {
        var input = SqlTransferOptions.ParseInputs(string.Empty, [path]);
        var output = SqlTransferOptions.Parse(string.Empty, path, SqlTransferOptions.CopyTo);
        await Assert.That(input.Format.ToString()).IsEqualTo(format);
        await Assert.That(output.Format.ToString()).IsEqualTo(format);
        await Assert.That(input.TextCompression).IsNull();
    }

    /// <summary>Accepts positive explicit input budgets, including the maximum representable value.</summary>
    /// <param name="value">Decoded byte budget.</param>
    /// <param name="expected">Expected limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1", 1L)]
    [Arguments("9223372036854775807", long.MaxValue)]
    public async Task PositiveDecodedLimit(string value, long expected)
    {
        var options = SqlTransferOptions.Parse($"MAX_DECODED_BYTES {value}", CsvPath, SqlTransferOptions.CopyFrom);
        await Assert.That(options.MaxDecodedBytes).IsEqualTo(expected);
    }

    /// <summary>Rejects malformed, nonpositive and overflowing decoded-byte budgets.</summary>
    /// <param name="value">Invalid budget.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0")]
    [Arguments("-1")]
    [Arguments("+1")]
    [Arguments("1.5")]
    [Arguments("9223372036854775808")]
    [Arguments("abc")]
    public async Task InvalidDecodedLimit(string value) =>
        await Assert.That(() => SqlTransferOptions.Parse($"MAX_DECODED_BYTES {value}", CsvPath, SqlTransferOptions.CopyFrom)).Throws<FormatException>();

    /// <summary>Rejects codecs unsupported for text and rejects input-only options on output.</summary>
    /// <param name="options">Invalid option list.</param>
    /// <param name="input">Whether parsing COPY FROM.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("COMPRESSION snappy", true)]
    [Arguments("COMPRESSION brotli", false)]
    [Arguments("COMPRESSION bogus", true)]
    [Arguments("COMPRESSION", false)]
    [Arguments("COMPRESSION gzip, COMPRESSION none", true)]
    [Arguments("MAX_DECODED_BYTES 1", false)]
    public async Task InvalidTextOptions(string options, bool input) =>
        await Assert.That(() => SqlTransferOptions.Parse(options, CsvPath, input ? SqlTransferOptions.CopyFrom : SqlTransferOptions.CopyTo)).Throws<FormatException>();

    /// <summary>Parquet output retains page codecs; text-only input options remain invalid.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParquetRestrictions()
    {
        await Assert.That(static () => SqlTransferOptions.ParseInputs(string.Empty, ["data.parquet.gz"])).Throws<FormatException>();
        var output = SqlTransferOptions.Parse("COMPRESSION snappy", ParquetPath, SqlTransferOptions.CopyTo);
        await Assert.That(output.Compression).IsEqualTo(ParquetCompression.Snappy);
        await Assert.That(output.TextCompression).IsNull();
        await Assert.That(static () => SqlTransferOptions.Parse("COMPRESSION auto", ParquetPath, SqlTransferOptions.CopyTo)).Throws<FormatException>();
        await Assert.That(static () => SqlTransferOptions.Parse("COMPRESSION gzip", ParquetPath, SqlTransferOptions.CopyFrom)).Throws<FormatException>();
        await Assert.That(static () => SqlTransferOptions.Parse("MAX_DECODED_BYTES 1", ParquetPath, SqlTransferOptions.CopyFrom)).Throws<FormatException>();
        await Assert.That(static () => SqlTransferOptions.ParseInputs("COMPRESSION gzip", [ParquetPath])).Throws<FormatException>();
    }

    /// <summary>Input lists require one format unless it is explicitly specified.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedInputs()
    {
        string[] paths = ["one.csv.gz", "two.json.zst"];
        await Assert.That(() => SqlTransferOptions.ParseInputs(string.Empty, paths)).Throws<FormatException>();
        var options = SqlTransferOptions.ParseInputs("FORMAT csv, COMPRESSION gzip, MAX_DECODED_BYTES 1", paths);
        await Assert.That(options.Format).IsEqualTo(SqlTransferFormat.Csv);
        await Assert.That(options.TextCompression).IsEqualTo(ParquetCompression.Gzip);
        await Assert.That(options.MaxDecodedBytes).IsEqualTo(1L);
    }
}
