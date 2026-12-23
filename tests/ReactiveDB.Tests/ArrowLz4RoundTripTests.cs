// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks LZ4-compressed Arrow IPC rows and managed slices.</summary>
public sealed class ArrowLz4RoundTripTests
{
    /// <summary>Binary column name.</summary>
    private const string BinaryColumn = "binary";

    /// <summary>Text column name.</summary>
    private const string TextColumn = "text";

    /// <summary>Integer column name.</summary>
    private const string IntegerColumn = "number";

    /// <summary>Boolean column name.</summary>
    private const string BooleanColumn = "flag";

    /// <summary>Number of rows crossing the record batch boundary.</summary>
    private const int RowCount = 4097;

    /// <summary>Number of rows in the first record batch.</summary>
    private const int FirstBatchRows = 4096;

    /// <summary>Expected number of record batches.</summary>
    private const int BatchCount = 2;

    /// <summary>Number of repeating value combinations.</summary>
    private const int ValueVariants = 4;

    /// <summary>Variant containing null values.</summary>
    private const int NullVariant = 2;

    /// <summary>First retained row, intentionally not byte aligned.</summary>
    private const int SliceStart = 3;

    /// <summary>Number of rows retained in the managed slice.</summary>
    private const int SliceLength = 29;

    /// <summary>Repeated Unicode text used for the compression comparison.</summary>
    private const string RepeatedText = "Repeated Arrow text: 東京, repeated Arrow text: 東京";

    /// <summary>Repeated binary data containing zero and non-UTF-8 bytes.</summary>
    private static readonly byte[] BinaryValue = [0, 255, 128, 192, 0, 254, 0, 255, 128, 192, 0, 254];

    /// <summary>Round trips multiple LZ4 batches and compares their size with uncompressed output.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Lz4RowsPreserveMixedValuesAcrossBatches(bool file)
    {
        var expected = CreateRows();
        await using var compressed = new MemoryStream();
        await using var uncompressed = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteLz4FileAsync(expected.ToAsyncEnumerable(), Schema(), compressed, CancellationToken.None)
            : await ArrowIpc.WriteLz4StreamAsync(expected.ToAsyncEnumerable(), Schema(), compressed, CancellationToken.None);
        var plainCount = file
            ? await ArrowIpc.WriteFileAsync(expected.ToAsyncEnumerable(), Schema(), uncompressed, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(expected.ToAsyncEnumerable(), Schema(), uncompressed, CancellationToken.None);

        await Assert.That(count).IsEqualTo((long)RowCount);
        await Assert.That(plainCount).IsEqualTo((long)RowCount);
        await Assert.That(compressed.Length < uncompressed.Length).IsTrue();
        await Assert.That(compressed.CanWrite).IsTrue();
        compressed.Position = 0;
        var batches = await ReadBatches(compressed, file).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(BatchCount);
        await Assert.That(batches[0].Length).IsEqualTo(FirstBatchRows);
        await Assert.That(batches[1].Length).IsEqualTo(RowCount - FirstBatchRows);
        await AssertRowsAsync(expected, 0, batches[0]);
        await AssertRowsAsync(expected, FirstBatchRows, batches[1]);
    }

    /// <summary>Round trips a non-byte-aligned slice with value and validity bitmaps.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Lz4ManagedSlicePreservesMixedValuesAtNonzeroOffset(bool file)
    {
        var expected = CreateRows();
        await using var source = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(expected.ToAsyncEnumerable(), Schema(), source, CancellationToken.None);
        source.Position = 0;
        var original = await ArrowIpc.ReadBatchesAsync(source, CancellationToken.None).FirstAsync();
        var slice = original.Slice(SliceStart, SliceLength);
        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteLz4FileAsync(slice, output, CancellationToken.None)
            : await ArrowIpc.WriteLz4StreamAsync(slice, output, CancellationToken.None);

        await Assert.That(count).IsEqualTo((long)SliceLength);
        output.Position = 0;
        var actual = await ReadBatches(output, file).SingleAsync();
        await Assert.That(actual.Length).IsEqualTo(SliceLength);
        await Assert.That(actual.Fields.SequenceEqual(original.Fields)).IsTrue();
        await AssertRowsAsync(expected, SliceStart, actual);
    }

    /// <summary>Reads batches using the selected framing.</summary>
    /// <param name="input">The encoded input.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The decoded batches.</returns>
    private static IAsyncEnumerable<ArrowManagedBatch> ReadBatches(Stream input, bool file) =>
        file ? ArrowIpc.ReadFileBatchesAsync(input, CancellationToken.None) : ArrowIpc.ReadBatchesAsync(input, CancellationToken.None);

    /// <summary>Creates the ordered mixed-type schema.</summary>
    /// <returns>The column types.</returns>
    private static Dictionary<string, Type> Schema() => new() { [BinaryColumn] = typeof(byte[]), [TextColumn] = typeof(string), [IntegerColumn] = typeof(int), [BooleanColumn] = typeof(bool) };

    /// <summary>Creates repeated values with empty cells, nulls, and alternating boolean bits.</summary>
    /// <returns>The input rows.</returns>
    private static IReadOnlyDictionary<string, object?>[] CreateRows()
    {
        var rows = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = (index % ValueVariants) switch
            {
                0 => new Dictionary<string, object?> { [BinaryColumn] = BinaryValue, [TextColumn] = RepeatedText, [IntegerColumn] = index, [BooleanColumn] = true },
                1 => new Dictionary<string, object?> { [BinaryColumn] = Array.Empty<byte>(), [TextColumn] = string.Empty, [IntegerColumn] = 0, [BooleanColumn] = false },
                NullVariant => new Dictionary<string, object?> { [BinaryColumn] = null, [TextColumn] = null, [IntegerColumn] = null, [BooleanColumn] = null },
                _ => new Dictionary<string, object?> { [BinaryColumn] = BinaryValue, [TextColumn] = null, [IntegerColumn] = index, [BooleanColumn] = false },
            };
        }

        return rows;
    }

    /// <summary>Compares each decoded value with the corresponding source row.</summary>
    /// <param name="expected">The source rows.</param>
    /// <param name="offset">The first source row to compare.</param>
    /// <param name="actual">The decoded batch.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] expected, int offset, ArrowManagedBatch actual)
    {
        await Assert.That(actual.ColumnCount).IsEqualTo(Schema().Count);
        for (var row = 0; row < actual.Length; row++)
        {
            for (var column = 0; column < actual.ColumnCount; column++)
            {
                var expectedValue = expected[row + offset][actual.GetName(column)];
                var actualValue = actual.GetValue(row, column);
                if (expectedValue is byte[] bytes)
                {
                    await Assert.That(actualValue is byte[] actualBytes && actualBytes.SequenceEqual(bytes)).IsTrue();
                }
                else
                {
                    await Assert.That(actualValue).IsEqualTo(expectedValue);
                }
            }
        }
    }
}
