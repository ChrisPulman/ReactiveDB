// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Verifies leased stream budgets against actual UTF-8 and binary IPC output.</summary>
public sealed class ArrowExportVariableTests
{
    /// <summary>Rows with equal aligned payload lengths.</summary>
    private const int SmallRows = 2;

    /// <summary>Text field name.</summary>
    private const string Text = "text";

    /// <summary>Binary field name.</summary>
    private const string Binary = "binary";

    /// <summary>Completes a linked enumeration with null variable-width cells at the exact byte ceiling.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExportsNullPayloads()
    {
        using var request = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var batch = new ArrowManagedBatch(
            [new(Text, true, ArrowIpcField.Utf8Width, false, false), new(Binary, true, ArrowIpcField.BinaryWidth, false, false)],
            [[null], [null]],
            0,
            1);
        var expected = await EncodeRowAsync(batch, 0);
        var exports = ArrowIpc.ExportBatchesAsync(batch, 1, expected.Length, MemoryPool<byte>.Shared, request.Token);
        await using var iterator = exports.GetAsyncEnumerator(enumeration.Token);
        await AssertNextAsync(iterator, expected);
        await Assert.That(await iterator.MoveNextAsync()).IsFalse();
    }

    /// <summary>Splits a window at the exact encoded byte limit while preserving successive row offsets.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SplitsAtExactEncodedLength()
    {
        var batch = (await CreateBatchAsync()).Slice(0, SmallRows);
        var first = await EncodeRowAsync(batch, 0);
        var second = await EncodeRowAsync(batch, 1);
        await Assert.That(second.Length).IsEqualTo(first.Length);
        var exports = ArrowIpc.ExportBatchesAsync(batch, batch.Length, first.Length, MemoryPool<byte>.Shared, CancellationToken.None);
        await using var iterator = exports.GetAsyncEnumerator();
        await AssertNextAsync(iterator, first);
        await AssertNextAsync(iterator, second);
        await Assert.That(await iterator.MoveNextAsync()).IsFalse();
    }

    /// <summary>Delivers a fitting prefix before rejecting an individual oversized row.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsOversizedSuffix()
    {
        var batch = (await CreateBatchAsync()).Slice(1, SmallRows);
        var first = await EncodeRowAsync(batch, 0);
        var exports = ArrowIpc.ExportBatchesAsync(batch, batch.Length, first.Length, MemoryPool<byte>.Shared, CancellationToken.None);
        await using var iterator = exports.GetAsyncEnumerator();
        await AssertNextAsync(iterator, first);
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Checks all stream bytes including frame metadata, padding and end marker.</summary>
    /// <param name="iterator">The leased stream sequence.</param>
    /// <param name="expected">Reference IPC stream for the current row.</param>
    /// <returns>Assertion completion after releasing the lease.</returns>
    private static async Task AssertNextAsync(IAsyncEnumerator<ArrowExportBatch> iterator, byte[] expected)
    {
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        using var lease = iterator.Current;
        await Assert.That(lease.RowCount).IsEqualTo(1);
        await Assert.That(lease.Memory.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Obtains the exact framed size and payload from the managed stream writer.</summary>
    /// <param name="batch">Decoded source window.</param>
    /// <param name="index">Window-relative row.</param>
    /// <returns>Complete one-row stream.</returns>
    private static async Task<byte[]> EncodeRowAsync(ArrowManagedBatch batch, int index)
    {
        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(batch.Slice(index, 1), output, CancellationToken.None);
        return output.ToArray();
    }

    /// <summary>Creates two distinct multibyte rows and a larger trailing payload.</summary>
    /// <returns>Decoded input with variable-width fields.</returns>
    private static async Task<ArrowManagedBatch> CreateBatchAsync()
    {
        const int largeBytes = 256;
        var schema = new Dictionary<string, Type> { [Text] = typeof(string), [Binary] = typeof(byte[]) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Text] = "東京", [Binary] = new byte[] { byte.MaxValue, 0 } },
            new Dictionary<string, object?> { [Text] = "é🌊", [Binary] = new byte[] { 0, byte.MaxValue, 1 } },
            new Dictionary<string, object?> { [Text] = "東京", [Binary] = new byte[largeBytes] },
        ];
        await using var input = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, input, CancellationToken.None);
        input.Position = 0;
        return await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
    }
}
