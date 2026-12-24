// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Round trips nested Arrow list views through IPC streams and files.</summary>
public sealed class ArrowListViewRoundTripTests
{
    /// <summary>Column containing a list view of nested list views.</summary>
    private const string NestedColumn = "nested";

    /// <summary>Column containing a list view of binary values.</summary>
    private const string BinaryColumn = "binary";

    /// <summary>Number of rows in the fixture.</summary>
    private const int RowCount = 4;

    /// <summary>Number of entries in the populated outer views.</summary>
    private const int PopulatedViewLength = 3;

    /// <summary>Number of entries in the populated inner view.</summary>
    private const int InnerViewLength = 2;

    /// <summary>Integer value following a null child slot.</summary>
    private const int FirstValue = 17;

    /// <summary>Integer value in the last row.</summary>
    private const int LastValue = -42;

    /// <summary>Binary data including zero and non-UTF-8 bytes.</summary>
    private static readonly byte[] BinaryValue = [0, 255, 128, 1];

    /// <summary>Checks null, empty and populated list views in both IPC formats.</summary>
    /// <param name="large">Whether to use 64-bit list views.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <param name="compression">The IPC buffer compression mode.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false, false, ArrowIpcCompression.None)]
    [Arguments(false, false, ArrowIpcCompression.Lz4)]
    [Arguments(false, false, ArrowIpcCompression.Zstandard)]
    [Arguments(false, true, ArrowIpcCompression.None)]
    [Arguments(false, true, ArrowIpcCompression.Lz4)]
    [Arguments(false, true, ArrowIpcCompression.Zstandard)]
    [Arguments(true, false, ArrowIpcCompression.None)]
    [Arguments(true, false, ArrowIpcCompression.Lz4)]
    [Arguments(true, false, ArrowIpcCompression.Zstandard)]
    [Arguments(true, true, ArrowIpcCompression.None)]
    [Arguments(true, true, ArrowIpcCompression.Lz4)]
    [Arguments(true, true, ArrowIpcCompression.Zstandard)]
    public async Task RoundTripsListViews(bool large, bool file, ArrowIpcCompression compression)
    {
        var schema = new Dictionary<string, ArrowNestedType>
        {
            [NestedColumn] = View(View(ArrowNestedType.Scalar(typeof(int)), large), large),
            [BinaryColumn] = View(ArrowNestedType.Scalar(typeof(byte[])), large),
        };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [NestedColumn] = null, [BinaryColumn] = null },
            new Dictionary<string, object?> { [NestedColumn] = Array.Empty<object?>(), [BinaryColumn] = Array.Empty<object?>() },
            new Dictionary<string, object?>
            {
                [NestedColumn] = new object?[] { null, Array.Empty<object?>(), new object?[] { null, FirstValue } },
                [BinaryColumn] = new object?[] { null, Array.Empty<byte>(), BinaryValue },
            },
            new Dictionary<string, object?> { [NestedColumn] = new object?[] { new object?[] { LastValue } }, [BinaryColumn] = new object?[] { BinaryValue } },
        ];

        await using var stream = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None)
            : await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)RowCount);
        stream.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileAsync(stream, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(stream, CancellationToken.None)).ToArrayAsync();

        await AssertValuesAsync(actual);
    }

    /// <summary>Checks all decoded list-view values.</summary>
    /// <param name="actual">The decoded rows.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertValuesAsync(IReadOnlyDictionary<string, object?>[] actual)
    {
        await Assert.That(actual.Length).IsEqualTo(RowCount);
        await Assert.That(actual[0][NestedColumn]).IsNull();
        await Assert.That(actual[0][BinaryColumn]).IsNull();
        await Assert.That((object?[])actual[1][NestedColumn]!).IsEmpty();
        await Assert.That((object?[])actual[1][BinaryColumn]!).IsEmpty();

        var nested = (object?[])actual[2][NestedColumn]!;
        await Assert.That(nested.Length).IsEqualTo(PopulatedViewLength);
        await Assert.That(nested[0]).IsNull();
        await Assert.That((object?[])nested[1]!).IsEmpty();
        var integers = (object?[])nested[2]!;
        await Assert.That(integers.Length).IsEqualTo(InnerViewLength);
        await Assert.That(integers[0]).IsNull();
        await Assert.That(integers[1]).IsEqualTo(FirstValue);

        var binary = (object?[])actual[2][BinaryColumn]!;
        await Assert.That(binary.Length).IsEqualTo(PopulatedViewLength);
        await Assert.That(binary[0]).IsNull();
        await Assert.That((byte[])binary[1]!).IsEmpty();
        await Assert.That(((byte[])binary[2]!).SequenceEqual(BinaryValue)).IsTrue();

        var lastNested = (object?[])actual[3][NestedColumn]!;
        await Assert.That(lastNested.Length).IsEqualTo(1);
        var lastIntegers = (object?[])lastNested[0]!;
        await Assert.That(lastIntegers.Length).IsEqualTo(1);
        await Assert.That(lastIntegers[0]).IsEqualTo(LastValue);
        var lastBinary = (object?[])actual[3][BinaryColumn]!;
        await Assert.That(lastBinary.Length).IsEqualTo(1);
        await Assert.That(((byte[])lastBinary[0]!).SequenceEqual(BinaryValue)).IsTrue();
    }

    /// <summary>Creates a list view with the selected offset width.</summary>
    /// <param name="element">The element type.</param>
    /// <param name="large">Whether to use 64-bit offsets.</param>
    /// <returns>The list-view type.</returns>
    private static ArrowNestedType View(ArrowNestedType element, bool large) =>
        large ? ArrowNestedType.LargeListView(element) : ArrowNestedType.ListView(element);
}
