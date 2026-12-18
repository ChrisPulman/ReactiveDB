// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Raw nested chunk alignment checks.</summary>
public sealed class ParquetNestedChunkTests
{
    /// <summary>Two levels or values.</summary>
    private const int Two = 2;

    /// <summary>Data offset.</summary>
    private const int Five = 5;

    /// <summary>Expected raw bytes.</summary>
    private static readonly byte[] Expected = [1, 0];

    /// <summary>Repeated values can exceed logical rows and dictionary offset determines the read start.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ReadsRepeatedRawBytes()
    {
        const int offset = 4;
        const int count = 3;
        await using var stream = new MemoryStream([0, 0, 0, 0, 1, 0]);
        var field = new Dictionary<int, object> { [1] = 1, [3] = Two };
        var detail = new Dictionary<int, object> { [1] = 1, [3] = new List<object> { "g"u8.ToArray(), "x"u8.ToArray() }, [4] = 0, [5] = count, [7] = Two, [9] = Five, [11] = offset };
        var chunk = new Dictionary<int, object> { [3] = detail };
        var leaf = new ParquetNestedLeaf(0, Two, 0, ["g", "x"], 1, 1, [1]);
        var result = await Parquet.ReadNestedChunkAsync(stream, field, chunk, leaf, 1, stream.Length, default);
        await Assert.That(result.Data).IsEquivalentTo(Expected);
        await Assert.That(result.ValueCount).IsEqualTo(count);
        await Assert.That(stream.Position).IsEqualTo(stream.Length);
    }

    /// <summary>Rejects missing metadata before reading.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsMalformedMetadata()
    {
        await using var stream = new MemoryStream(new byte[8]);
        var leaf = new ParquetNestedLeaf(0, 1, 0, ["x"], 0, 0, []);
        var field = new Dictionary<int, object>();
        var chunk = new Dictionary<int, object>();
        await Assert.That(async () => await Parquet.ReadNestedChunkAsync(stream, field, chunk, leaf, 1, stream.Length, default)).Throws<FormatException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await Parquet.ReadNestedChunkAsync(stream, field, chunk, leaf, 1, stream.Length, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Validates dimensions and metadata before any page decoding.</summary>
    /// <param name="scenario">Malformed metadata variation.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    [Arguments(8)]
    [Arguments(9)]
    [Arguments(10)]
    [Arguments(11)]
    [Arguments(12)]
    [Arguments(13)]
    [Arguments(14)]
    public async Task RejectsInvalidDimensions(int scenario)
    {
        const int extent = 8;
        const int chunkSize = 4;
        const int maximum = 16_777_217;
        await using var stream = new MemoryStream(new byte[extent]);
        var field = new Dictionary<int, object> { [1] = 1, [3] = 0 };
        var detail = new Dictionary<int, object> { [1] = 1, [3] = new List<object> { "x"u8.ToArray() }, [4] = 0, [5] = 1, [7] = chunkSize, [9] = chunkSize };
        var chunk = new Dictionary<int, object> { [3] = detail };
        var leaf = new ParquetNestedLeaf(0, 1, 0, ["x"], 0, 0, []);
        long rows = 1;
        long footer = extent;

        Action[] mutate =
        [
            () => rows = -1,
            () => rows = maximum,
            () => footer++,
            () => field[3] = -1,
            () => field[3] = extent,
            () => field[5] = 0,
            () => chunk[1] = "external",
            () => detail[1] = 0,
            () => detail[3] = new List<object>(),
            () => detail[5] = -1,
            () => detail[5] = maximum,
            () => detail[5] = 0,
            () => detail[3] = new List<object> { "y"u8.ToArray() },
            () => field[2] = -1,
            () => detail[4] = extent,
        ];
        mutate[scenario]();

        await Assert.That(async () => await Parquet.ReadNestedChunkAsync(stream, field, chunk, leaf, rows, footer, default)).Throws<FormatException>();
    }

    /// <summary>Rejects streams without the required capabilities.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsUnusableStreams()
    {
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        var leaf = new ParquetNestedLeaf(0, 1, 0, ["x"], 0, 0, []);
        var field = new Dictionary<int, object>();
        await Assert.That(async () => await Parquet.ReadNestedChunkAsync(closed, field, field, leaf, 0, 0, default)).Throws<ArgumentException>();
        await using var memory = new MemoryStream();
        await using var nonseekable = new System.IO.Compression.GZipStream(memory, System.IO.Compression.CompressionMode.Decompress);
        await Assert.That(async () => await Parquet.ReadNestedChunkAsync(nonseekable, field, field, leaf, 0, 0, default)).Throws<ArgumentException>();
    }

    /// <summary>Validates fixed physical widths separately from page bytes.</summary>
    /// <param name="width">Physical byte width.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task ChecksFixedWidth(int width)
    {
        const int fixedType = 7;
        const int offset = 4;
        await using var stream = new MemoryStream(new byte[offset]);
        var field = new Dictionary<int, object> { [1] = fixedType, [2] = width, [3] = 0 };
        var detail = new Dictionary<int, object> { [1] = fixedType, [3] = new List<object> { "x"u8.ToArray() }, [4] = 0, [5] = 0, [7] = 0, [9] = offset };
        var chunk = new Dictionary<int, object> { [3] = detail };
        var leaf = new ParquetNestedLeaf(0, 1, 0, ["x"], 0, 0, []);
        if (width == 0)
        {
            await Assert.That(async () => await Parquet.ReadNestedChunkAsync(stream, field, chunk, leaf, 0, offset, default)).Throws<FormatException>();
        }
        else
        {
            var result = await Parquet.ReadNestedChunkAsync(stream, field, chunk, leaf, 0, offset, default);
            await Assert.That(result.Width).IsEqualTo(width);
        }
    }
}
