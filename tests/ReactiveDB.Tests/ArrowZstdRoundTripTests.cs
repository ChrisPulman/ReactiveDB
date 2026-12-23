// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Round trips compressed and uncompressed Arrow IPC streams and files.</summary>
public sealed class ArrowZstdRoundTripTests
{
    /// <summary>Binary column name.</summary>
    private const string BinaryColumn = "binary";

    /// <summary>Text column name.</summary>
    private const string TextColumn = "text";

    /// <summary>Integer column name.</summary>
    private const string IntegerColumn = "number";

    /// <summary>Number of rows required to cross the writer's record batch boundary.</summary>
    private const int RowCount = 4097;

    /// <summary>Number of rows in the first record batch.</summary>
    private const int FirstBatchRows = 4096;

    /// <summary>Expected number of record batches.</summary>
    private const int BatchCount = 2;

    /// <summary>Number of distinct combinations of null, empty, and nonempty values.</summary>
    private const int ValueVariants = 4;

    /// <summary>Variant index containing null values in every column.</summary>
    private const int NullVariant = 2;

    /// <summary>Repeated text to make the size comparison meaningful.</summary>
    private const string RepeatedText = "Repeated Arrow text: 東京, repeated Arrow text: 東京";

    /// <summary>Repeated binary data containing zero and non-UTF-8 bytes.</summary>
    private static readonly byte[] BinaryValue = [0, 255, 128, 192, 0, 254, 0, 255, 128, 192, 0, 254];

    /// <summary>Checks values, batch boundaries, and size for both IPC formats.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsMultipleMixedBatches(bool file)
    {
        var expected = CreateRows();
        var schema = Schema();
        await using var compressed = new MemoryStream();
        await using var uncompressed = new MemoryStream();
        var compressedCount = file
            ? await ArrowIpc.WriteZstdFileAsync(expected.ToAsyncEnumerable(), schema, compressed, CancellationToken.None)
            : await ArrowIpc.WriteZstdStreamAsync(expected.ToAsyncEnumerable(), schema, compressed, CancellationToken.None);
        var uncompressedCount = file
            ? await ArrowIpc.WriteFileAsync(expected.ToAsyncEnumerable(), schema, uncompressed, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(expected.ToAsyncEnumerable(), schema, uncompressed, CancellationToken.None);

        await Assert.That(compressedCount).IsEqualTo((long)RowCount);
        await Assert.That(uncompressedCount).IsEqualTo((long)RowCount);
        await Assert.That(compressed.CanWrite).IsTrue();
        await Assert.That(compressed.Length < uncompressed.Length).IsTrue();
        await AssertRoundTripAsync(compressed, expected, file);
        await AssertRoundTripAsync(uncompressed, expected, file);
    }

    /// <summary>Checks that empty compressed inputs remain readable in both formats.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsEmptyInput(bool file)
    {
        IReadOnlyDictionary<string, object?>[] expected = [];
        await using var output = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteZstdFileAsync(expected.ToAsyncEnumerable(), Schema(), output, CancellationToken.None)
            : await ArrowIpc.WriteZstdStreamAsync(expected.ToAsyncEnumerable(), Schema(), output, CancellationToken.None);
        await Assert.That(written).IsEqualTo(0L);
        output.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileAsync(output, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(output, CancellationToken.None)).ToArrayAsync();
        await Assert.That(actual).IsEmpty();
    }

    /// <summary>Creates the ordered mixed-type schema.</summary>
    /// <returns>Column names and types.</returns>
    private static Dictionary<string, Type> Schema() => new() { [BinaryColumn] = typeof(byte[]), [TextColumn] = typeof(string), [IntegerColumn] = typeof(int) };

    /// <summary>Creates repeatable mixed values, including null and empty cells.</summary>
    /// <returns>The input rows.</returns>
    private static IReadOnlyDictionary<string, object?>[] CreateRows()
    {
        var rows = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = (index % ValueVariants) switch
            {
                0 => new Dictionary<string, object?> { [BinaryColumn] = BinaryValue, [TextColumn] = RepeatedText, [IntegerColumn] = index },
                1 => new Dictionary<string, object?> { [BinaryColumn] = Array.Empty<byte>(), [TextColumn] = string.Empty, [IntegerColumn] = 0 },
                NullVariant => new Dictionary<string, object?> { [BinaryColumn] = null, [TextColumn] = null, [IntegerColumn] = null },
                _ => new Dictionary<string, object?> { [BinaryColumn] = BinaryValue, [TextColumn] = null, [IntegerColumn] = index },
            };
        }

        return rows;
    }

    /// <summary>Checks record batch boundaries and every decoded value.</summary>
    /// <param name="input">Written IPC payload.</param>
    /// <param name="expected">Original rows.</param>
    /// <param name="file">Whether the payload uses file framing.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRoundTripAsync(MemoryStream input, IReadOnlyDictionary<string, object?>[] expected, bool file)
    {
        input.Position = 0;
        var batches = await (file
            ? ArrowIpc.ReadFileBatchesAsync(input, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(input, CancellationToken.None)).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(BatchCount);
        await Assert.That(batches[0].Length).IsEqualTo(FirstBatchRows);
        await Assert.That(batches[1].Length).IsEqualTo(RowCount - FirstBatchRows);

        input.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileAsync(input, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(input, CancellationToken.None)).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index][TextColumn]).IsEqualTo(expected[index][TextColumn]);
            await Assert.That(actual[index][IntegerColumn]).IsEqualTo(expected[index][IntegerColumn]);
            if (expected[index][BinaryColumn] is byte[] bytes)
            {
                await Assert.That(((byte[])actual[index][BinaryColumn]!).SequenceEqual(bytes)).IsTrue();
            }
            else
            {
                await Assert.That(actual[index][BinaryColumn]).IsNull();
            }
        }
    }
}
