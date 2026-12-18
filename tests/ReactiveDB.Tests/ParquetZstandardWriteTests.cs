// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies Zstandard output and Parquet wire metadata.</summary>
public sealed class ParquetZstandardWriteTests
{
    /// <summary>Repeated fixture value.</summary>
    private const string FixtureValue = "value";

    /// <summary>Fixture row count.</summary>
    private const int RowCount = 2;

    /// <summary>Unsupported public codec identifier.</summary>
    private const ParquetCompression InvalidCodec = (ParquetCompression)6;

    /// <summary>Verifies complete frames for data and dictionary pages.</summary>
    /// <param name="dictionary">Whether to write dictionary pages.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesFrames(bool dictionary)
    {
        const int headerSizeField = 3;
        const int pageTypeField = 1;
        const int dictionaryPageType = 2;
        const int wireCodec = 6;
        const int fileHeaderLength = 4;
        await using var stream = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(string) }, stream, ParquetCompression.Zstandard, false, dictionary, CancellationToken.None);
        var bytes = stream.ToArray();
        var offset = fileHeaderLength;
        var first = ParquetCompact.Read(bytes, ref offset);
        await Assert.That(Convert.ToInt32(first[pageTypeField])).IsEqualTo(dictionary ? dictionaryPageType : 0);
        var count = dictionary ? RowCount : 1;
        using var decoder = new ZstdSharp.Decompressor();
        for (var i = 0; i < count; i++)
        {
            var header = i == 0 ? first : ParquetCompact.Read(bytes, ref offset);
            var size = Convert.ToInt32(header[headerSizeField]);
            var frame = bytes.AsSpan(offset, size).ToArray();
            await Assert.That(frame[..fileHeaderLength]).IsEquivalentTo(Convert.FromHexString("28B52FFD"));
            var decoded = decoder.Unwrap(frame).ToArray();
            await Assert.That(decoded.Length).IsEqualTo(Convert.ToInt32(header[2]));
            offset += size;
        }

        stream.Position = 0;
        var columns = await Parquet.ReadColumnMetadataAsync(stream, CancellationToken.None);
        await Assert.That(columns[0].Codec).IsEqualTo((long)wireCodec);
        stream.Position = 0;
        var rows = 0;
        await foreach (var row in Parquet.ReadAsync(stream, CancellationToken.None))
        {
            await Assert.That(row["x"]).IsEqualTo(FixtureValue);
            rows++;
        }

        await Assert.That(rows).IsEqualTo(RowCount);
    }

    /// <summary>Checks input validation and independently decodable empty frames.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Bounds()
    {
        const int oversized = 67_108_865;
        await Assert.That(static () => ParquetZstandard.Compress(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetZstandard.Compress(new byte[oversized])).Throws<ArgumentOutOfRangeException>();
        using var decoder = new ZstdSharp.Decompressor();
        await Assert.That(decoder.Unwrap(ParquetZstandard.Compress([])).ToArray()).IsEmpty();
        await using var output = new MemoryStream();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(string) }, output, InvalidCodec, CancellationToken.None).AsTask());
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Provides repeated values for dictionary encoding.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["x"] = FixtureValue };
        yield return new Dictionary<string, object?> { ["x"] = FixtureValue };
    }
}
