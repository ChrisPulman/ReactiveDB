// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Preserves scalar metadata and values through sliced managed and leased exports.</summary>
public sealed class ArrowScalarLeaseTests
{
    /// <summary>Checks nonzero nested windows and exact-sized independent scalar streams.</summary>
    /// <param name="bitWidth">The decimal storage width.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(128)]
    [Arguments(256)]
    public async Task SlicedScalarsRetainMetadataAndExactLeaseBytes(int bitWidth)
    {
        const int windowRows = 2;
        var source = await CreateAsync(bitWidth);
        var window = source.Slice(1, windowRows).Slice(0, windowRows);
        await Assert.That(window.GetDecimalType(0)).IsEqualTo(source.GetDecimalType(0));
        await Assert.That(window.GetValue(0, 0)).IsNull();
        await Assert.That(window.GetValue(0, 1)).IsNull();
        await Assert.That(window.GetValue(1, 0)).IsEqualTo(source.GetValue(windowRows, 0));
        await Assert.That(window.GetValue(1, 1)).IsEqualTo(source.GetValue(windowRows, 1));
        await Assert.That(window.GetValue(1, windowRows)).IsNull();
        await using var reference = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(window, reference, CancellationToken.None);
        var expected = reference.ToArray();
        var count = 0;
        await foreach (var lease in ArrowIpc.ExportBatchesAsync(window, windowRows, expected.Length, MemoryPool<byte>.Shared, CancellationToken.None))
        {
            using (lease)
            {
                await Assert.That(lease.RowCount).IsEqualTo(windowRows);
                await Assert.That(lease.Memory.Length).IsEqualTo(expected.Length);
                await Assert.That(lease.Memory.Span.SequenceEqual(expected)).IsTrue();
                await using var encoded = new MemoryStream(lease.Memory.ToArray());
                var decoded = await ArrowIpc.ReadBatchesAsync(encoded, CancellationToken.None).SingleAsync();
                await AssertWindowAsync(window, decoded);
                count++;
            }
        }

        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Checks single-row leases and rejects a byte budget one byte below a complete row.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SingleRowLeasesRespectExactByteLimit()
    {
        const int bitWidth = 256;
        const int windowRows = 2;
        var source = (await CreateAsync(bitWidth)).Slice(1, windowRows);
        var offset = 0;
        foreach (var row in Enumerable.Range(0, windowRows))
        {
            var window = source.Slice(row, 1);
            await using var reference = new MemoryStream();
            _ = await ArrowIpc.WriteStreamAsync(window, reference, CancellationToken.None);
            var expected = reference.ToArray();
            await using var iterator = ArrowIpc.ExportBatchesAsync(window, 1, expected.Length, MemoryPool<byte>.Shared, CancellationToken.None).GetAsyncEnumerator();
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            using (var lease = iterator.Current)
            {
                await Assert.That(lease.RowCount).IsEqualTo(1);
                await Assert.That(lease.Memory.Length).IsEqualTo(expected.Length);
                await Assert.That(lease.Memory.Span.SequenceEqual(expected)).IsTrue();
                await using var encoded = new MemoryStream(lease.Memory.ToArray());
                var decoded = await ArrowIpc.ReadBatchesAsync(encoded, CancellationToken.None).SingleAsync();
                await AssertWindowAsync(window, decoded);
            }

            await Assert.That(await iterator.MoveNextAsync()).IsFalse();
            await using var tooSmall = ArrowIpc.ExportBatchesAsync(window, 1, expected.Length - 1, MemoryPool<byte>.Shared, CancellationToken.None).GetAsyncEnumerator();
            await Assert.That(async () => await tooSmall.MoveNextAsync()).Throws<InvalidDataException>();
            offset++;
        }

        await Assert.That(offset).IsEqualTo(windowRows);
    }

    /// <summary>Compares scalar values and decimal declarations after reimport.</summary>
    /// <param name="expected">Original managed window.</param>
    /// <param name="actual">Reimported independent stream.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertWindowAsync(ArrowManagedBatch expected, ArrowManagedBatch actual)
    {
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        await Assert.That(actual.Fields.SequenceEqual(expected.Fields)).IsTrue();
        await Assert.That(actual.GetDecimalType(0)).IsEqualTo(expected.GetDecimalType(0));
        for (var row = 0; row < expected.Length; row++)
        {
            for (var column = 0; column < expected.ColumnCount; column++)
            {
                await Assert.That(actual.GetValue(row, column)).IsEqualTo(expected.GetValue(row, column));
            }
        }
    }

    /// <summary>Creates decimal, signed year-month interval and all-null columns.</summary>
    /// <param name="bitWidth">The decimal storage width.</param>
    /// <returns>A decoded owned batch.</returns>
    private static async Task<ArrowManagedBatch> CreateAsync(int bitWidth)
    {
        const string amount = "amount";
        const string interval = "interval";
        const string missing = "missing";
        const int precision = 30;
        const int scale = 3;
        const int positiveMonths = 25;
        const int negativeMonths = -14;
        const long coefficient = 123_456_789_012_345;
        var schema = new Dictionary<string, Type> { [amount] = typeof(ArrowDecimalValue), [interval] = typeof(ArrowYearMonthInterval), [missing] = typeof(DBNull) };
        var decimalTypes = new Dictionary<string, ArrowDecimalType> { [amount] = new(precision, scale, bitWidth) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [amount] = new ArrowDecimalValue(BigInteger.One, scale), [interval] = new ArrowYearMonthInterval(positiveMonths), [missing] = null },
            new Dictionary<string, object?> { [amount] = null, [interval] = null, [missing] = null },
            new Dictionary<string, object?> { [amount] = new ArrowDecimalValue(new BigInteger(-coefficient), scale), [interval] = new ArrowYearMonthInterval(negativeMonths), [missing] = null },
        ];
        await using var input = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, decimalTypes, input, CancellationToken.None);
        input.Position = 0;
        return await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
    }
}
