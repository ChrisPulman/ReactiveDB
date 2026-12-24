// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Verifies leased exports of binary and UTF-8 view fields.</summary>
public sealed class ArrowByteViewLeaseTests
{
    /// <summary>Binary view field name.</summary>
    private const string Binary = "binary";

    /// <summary>UTF-8 view field name.</summary>
    private const string Text = "text";

    /// <summary>Number of input rows.</summary>
    private const int RowCount = 4;

    /// <summary>Number of inline rows used to test byte-budget splitting.</summary>
    private const int InlineRows = 2;

    /// <summary>Index of the null row.</summary>
    private const int NullRow = 2;

    /// <summary>Index of the out-of-line row.</summary>
    private const int LongRow = 3;

    /// <summary>Out-of-line UTF-8 value, longer than the inline view capacity.</summary>
    private const string LongText = "a longer UTF-8 value 東京";

    /// <summary>First inline binary value.</summary>
    private static readonly byte[] FirstBytes = [1, 2, 3, 4];

    /// <summary>Second inline binary value.</summary>
    private static readonly byte[] SecondBytes = [5, 6, 7, 8];

    /// <summary>Out-of-line binary value.</summary>
    private static readonly byte[] LongBytes = "a longer UTF-8 value 東京"u8.ToArray();

    /// <summary>Exports all view values at the exact complete-stream size.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExportsExactSizeWithInlineLongAndNullValues()
    {
        var source = await CreateBatchAsync();
        var expected = await EncodeAsync(source);
        await using var iterator = ArrowIpc.ExportBatchesAsync(source, RowCount, expected.Length, MemoryPool<byte>.Shared, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        using (var lease = iterator.Current)
        {
            await Assert.That(lease.RowCount).IsEqualTo(RowCount);
            await Assert.That(lease.Memory.Length).IsEqualTo(expected.Length);
            await Assert.That(lease.Memory.Span.SequenceEqual(expected)).IsTrue();
            var actual = await DecodeAsync(lease);
            await Assert.That(actual.Fields.SequenceEqual(source.Fields)).IsTrue();
            await Assert.That(((byte[])actual.GetValue(0, 0)!).SequenceEqual(FirstBytes)).IsTrue();
            await Assert.That(actual.GetValue(0, 1)).IsEqualTo("four");
            await Assert.That(((byte[])actual.GetValue(1, 0)!).SequenceEqual(SecondBytes)).IsTrue();
            await Assert.That(actual.GetValue(1, 1)).IsEqualTo("five");
            await Assert.That(actual.GetValue(NullRow, 0)).IsNull();
            await Assert.That(actual.GetValue(NullRow, 1)).IsNull();
            await Assert.That(((byte[])actual.GetValue(LongRow, 0)!).SequenceEqual(LongBytes)).IsTrue();
            await Assert.That(actual.GetValue(LongRow, 1)).IsEqualTo(LongText);
        }

        await Assert.That(await iterator.MoveNextAsync()).IsFalse();
    }

    /// <summary>Splits at an exact one-row byte budget and preserves both view values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SplitsAtExactByteBudget()
    {
        var source = (await CreateBatchAsync()).Slice(0, InlineRows);
        var first = await EncodeAsync(source.Slice(0, 1));
        var second = await EncodeAsync(source.Slice(1, 1));
        var combined = await EncodeAsync(source);
        await Assert.That(second.Length).IsEqualTo(first.Length);
        await Assert.That(combined.Length).IsGreaterThan(first.Length);
        await using var iterator = ArrowIpc.ExportBatchesAsync(source, InlineRows, first.Length, MemoryPool<byte>.Shared, CancellationToken.None).GetAsyncEnumerator();
        for (var row = 0; row < InlineRows; row++)
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            using var lease = iterator.Current;
            var expected = row == 0 ? first : second;
            await Assert.That(lease.RowCount).IsEqualTo(1);
            await Assert.That(lease.Memory.Length).IsEqualTo(expected.Length);
            await Assert.That(lease.Memory.Span.SequenceEqual(expected)).IsTrue();
            var actual = await DecodeAsync(lease);
            await Assert.That(actual.Fields.SequenceEqual(source.Fields)).IsTrue();
            await Assert.That(((byte[])actual.GetValue(0, 0)!).SequenceEqual((byte[])source.GetValue(row, 0)!)).IsTrue();
            await Assert.That(actual.GetValue(0, 1)).IsEqualTo(source.GetValue(row, 1));
        }

        await Assert.That(await iterator.MoveNextAsync()).IsFalse();
    }

    /// <summary>Preserves inline, null and out-of-line values when a byte budget splits the batch.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SplitsMixedValuesByByteBudget()
    {
        var source = await CreateBatchAsync();
        var budget = 0;
        for (var row = 0; row < source.Length; row++)
        {
            budget = Math.Max(budget, (await EncodeAsync(source.Slice(row, 1))).Length);
        }

        await Assert.That((await EncodeAsync(source)).Length).IsGreaterThan(budget);
        var offset = 0;
        var count = 0;
        await foreach (var lease in ArrowIpc.ExportBatchesAsync(source, RowCount, budget, MemoryPool<byte>.Shared, CancellationToken.None))
        {
            using (lease)
            {
                await Assert.That(lease.Memory.Length).IsLessThanOrEqualTo(budget);
                var actual = await DecodeAsync(lease);
                await Assert.That(actual.Length).IsEqualTo(lease.RowCount);
                await Assert.That(actual.Fields.SequenceEqual(source.Fields)).IsTrue();
                for (var row = 0; row < actual.Length; row++)
                {
                    var expectedBinary = (byte[]?)source.GetValue(offset + row, 0);
                    if (expectedBinary is null)
                    {
                        await Assert.That(actual.GetValue(row, 0)).IsNull();
                    }
                    else
                    {
                        await Assert.That(((byte[])actual.GetValue(row, 0)!).SequenceEqual(expectedBinary)).IsTrue();
                    }

                    await Assert.That(actual.GetValue(row, 1)).IsEqualTo(source.GetValue(offset + row, 1));
                }

                offset += actual.Length;
                count++;
            }
        }

        await Assert.That(count).IsGreaterThan(1);
        await Assert.That(offset).IsEqualTo(RowCount);
    }

    /// <summary>Exports an empty trailing slice as one exact-sized stream with its view schema.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExportsEmptySlice()
    {
        var source = await CreateBatchAsync();
        var empty = source.Slice(source.Length, 0);
        var expected = await EncodeAsync(empty);
        await using var iterator = ArrowIpc.ExportBatchesAsync(empty, RowCount, expected.Length, MemoryPool<byte>.Shared, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        using (var lease = iterator.Current)
        {
            await Assert.That(lease.RowCount).IsEqualTo(0);
            await Assert.That(lease.Memory.Length).IsEqualTo(expected.Length);
            await Assert.That(lease.Memory.Span.SequenceEqual(expected)).IsTrue();
            var actual = await DecodeAsync(lease);
            await Assert.That(actual.Length).IsEqualTo(0);
            await Assert.That(actual.Fields.SequenceEqual(source.Fields)).IsTrue();
        }

        await Assert.That(await iterator.MoveNextAsync()).IsFalse();
    }

    /// <summary>Writes and reads a fixture containing both view types.</summary>
    /// <returns>The decoded batch.</returns>
    private static async Task<ArrowManagedBatch> CreateBatchAsync()
    {
        var schema = new Dictionary<string, ArrowNestedType> { [Binary] = ArrowNestedType.BinaryView(), [Text] = ArrowNestedType.Utf8View() };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Binary] = FirstBytes, [Text] = "four" },
            new Dictionary<string, object?> { [Binary] = SecondBytes, [Text] = "five" },
            new Dictionary<string, object?> { [Binary] = null, [Text] = null },
            new Dictionary<string, object?> { [Binary] = LongBytes, [Text] = LongText },
        ];
        await using var stream = new MemoryStream();
        await Assert.That(await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None)).IsEqualTo((long)RowCount);
        stream.Position = 0;
        return await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
    }

    /// <summary>Writes a batch to a complete reference stream.</summary>
    /// <param name="batch">Batch or visible slice.</param>
    /// <returns>The complete encoded stream.</returns>
    private static async Task<byte[]> EncodeAsync(ArrowManagedBatch batch)
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(batch, stream, CancellationToken.None);
        return stream.ToArray();
    }

    /// <summary>Reads one independent leased stream.</summary>
    /// <param name="lease">The leased stream.</param>
    /// <returns>The decoded batch.</returns>
    private static async Task<ArrowManagedBatch> DecodeAsync(ArrowExportBatch lease)
    {
        await using var stream = new MemoryStream(lease.Memory.ToArray(), false);
        return await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
    }
}
