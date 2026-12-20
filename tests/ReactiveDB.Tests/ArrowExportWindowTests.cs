// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Verifies the record boundaries of independently readable Arrow leases.</summary>
public sealed class ArrowExportWindowTests
{
    /// <summary>Maximum rows in an exported record batch.</summary>
    private const int RowLimit = 4096;

    /// <summary>Byte budget large enough to let the row limit determine chunking.</summary>
    private const int Budget = 65_536;

    /// <summary>Preserves the schema and emits exactly one record for an empty trailing slice.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExportsEmptyWindow()
    {
        var source = await CreateBatchAsync();
        var window = source.Slice(source.Length, 0);
        var count = 0;
        await foreach (var lease in ArrowIpc.ExportBatchesAsync(window, int.MaxValue, Budget, MemoryPool<byte>.Shared, CancellationToken.None))
        {
            using (lease)
            {
                var batch = await DecodeAsync(lease);
                await Assert.That(batch.Length).IsEqualTo(0);
                await Assert.That(batch.Fields.SequenceEqual(source.Fields)).IsTrue();
                count++;
            }
        }

        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Caps unlimited requests and preserves the entire nonzero slice across leases.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CapsLargeRowRequests()
    {
        const int expectedLeases = 2;
        var source = await CreateBatchAsync();
        var window = source.Slice(1, RowLimit + 1);
        var count = 0;
        var offset = 0;
        await foreach (var lease in ArrowIpc.ExportBatchesAsync(window, int.MaxValue, Budget, MemoryPool<byte>.Shared, CancellationToken.None))
        {
            using (lease)
            {
                var batch = await DecodeAsync(lease);
                await Assert.That(batch.Length).IsEqualTo(Math.Min(RowLimit, window.Length - offset));
                await Assert.That(batch.Fields.SequenceEqual(source.Fields)).IsTrue();
                await Assert.That(batch.Columns[0].AsSpan().SequenceEqual(window.Window(0, offset, batch.Length))).IsTrue();
                offset += batch.Length;
                count++;
            }
        }

        await Assert.That(count).IsEqualTo(expectedLeases);
        await Assert.That(offset).IsEqualTo(window.Length);
    }

    /// <summary>Reads a complete stream from a single lease.</summary>
    /// <param name="lease">The exported record.</param>
    /// <returns>Decoded record with the advertised row count.</returns>
    private static async Task<ArrowManagedBatch> DecodeAsync(ArrowExportBatch lease)
    {
        await using var stream = new MemoryStream(lease.Memory.ToArray(), false);
        var batch = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(batch.Length).IsEqualTo(lease.RowCount);
        return batch;
    }

    /// <summary>Creates a single record larger than the writer row cap with sequential integers.</summary>
    /// <returns>Source record.</returns>
    private static async Task<ArrowManagedBatch> CreateBatchAsync()
    {
        const int extraRows = 2;
        const int rows = RowLimit + extraRows;
        var body = new byte[rows * sizeof(int)];
        for (var index = 0; index < rows; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(index * sizeof(int)), index);
        }

        var header = ArrowFlatBuilder.Batch(rows, [rows, 0], [0, 0, 0, body.Length]);
        await using var input = new MemoryStream(ArrowFlatBuilder.IntStream(false, header, body));
        return await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
    }
}
