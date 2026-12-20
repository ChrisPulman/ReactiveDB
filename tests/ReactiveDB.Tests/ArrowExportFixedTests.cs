// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Checks exact byte limits for aligned Arrow bitmaps and fixed-width columns.</summary>
public sealed class ArrowExportFixedTests
{
    /// <summary>Splits a nonzero window before its validity and Boolean bitmaps require another aligned word.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExactBitmapBoundary()
    {
        const int wordBits = 64;
        const int length = wordBits + 1;
        const int prefix = 1;
        const int parity = 2;
        var schema = new Dictionary<string, Type> { ["flag"] = typeof(bool), ["value"] = typeof(long) };
        var rows = new IReadOnlyDictionary<string, object?>[prefix + length];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { ["flag"] = index == wordBits ? null : index % parity == 0, ["value"] = index == prefix ? null : (long)index };
        }

        await using var input = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, input, CancellationToken.None);
        input.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        var window = batch.Slice(prefix, length);
        var first = await EncodeAsync(window.Slice(0, wordBits));
        var last = await EncodeAsync(window.Slice(wordBits, 1));
        await using var enumerator = ArrowIpc.ExportBatchesAsync(window, length, first.Length, MemoryPool<byte>.Shared, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        using (var lease = enumerator.Current)
        {
            await Assert.That(lease.RowCount).IsEqualTo(wordBits);
            await Assert.That(lease.Memory.Span.SequenceEqual(first)).IsTrue();
        }

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        using (var lease = enumerator.Current)
        {
            await Assert.That(lease.RowCount).IsEqualTo(1);
            await Assert.That(lease.Memory.Span.SequenceEqual(last)).IsTrue();
        }

        await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
    }

    /// <summary>Encodes an independent reference stream including all framing and padding.</summary>
    /// <param name="batch">Source window.</param>
    /// <returns>Expected IPC bytes.</returns>
    private static async Task<byte[]> EncodeAsync(ArrowManagedBatch batch)
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(batch, stream, CancellationToken.None);
        return stream.ToArray();
    }
}
