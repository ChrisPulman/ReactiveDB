// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Verifies complete leased streams for wide Arrow fields.</summary>
public sealed class ArrowWideLeaseTests
{
    /// <summary>Checks exact budgets and independently readable split records containing nulls.</summary>
    /// <param name="kind">Arrow union discriminator.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)19)]
    [Arguments((byte)20)]
    [Arguments((byte)15)]
    public async Task ExportsExactSizeAndSplits(byte kind)
    {
        const int rows = 3;
        const int width = 2;
        const byte fixedSizeBinaryKind = 15;
        const byte firstAndLastValid = 5;
        byte[] data = [65, 66, 0, 0, 67, 68];
        long[]? offsets = kind == fixedSizeBinaryKind ? null : [0, width, width + width, data.Length];
        var bytes = ArrowWideFixture.Stream(kind, rows, data, offsets, kind == fixedSizeBinaryKind ? width : null, [firstAndLastValid], 1);
        await using var input = new MemoryStream(bytes);
        var source = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(source, output, CancellationToken.None);
        var expected = output.ToArray();
        var count = 0;
        await foreach (var lease in ArrowIpc.ExportBatchesAsync(source, rows, expected.Length, MemoryPool<byte>.Shared, CancellationToken.None))
        {
            using (lease)
            {
                await Assert.That(lease.RowCount).IsEqualTo(rows);
                await Assert.That(lease.Memory.Length).IsEqualTo(expected.Length);
                await Assert.That(lease.Memory.Span.SequenceEqual(expected)).IsTrue();
                count++;
            }
        }

        await Assert.That(count).IsEqualTo(1);
        var offset = 0;
        await foreach (var lease in ArrowIpc.ExportBatchesAsync(source, 1, expected.Length, MemoryPool<byte>.Shared, CancellationToken.None))
        {
            using (lease)
            {
                await using var split = new MemoryStream(lease.Memory.ToArray());
                var decoded = await ArrowIpc.ReadBatchesAsync(split, CancellationToken.None).SingleAsync();
                await Assert.That(lease.RowCount).IsEqualTo(1);
                await Assert.That(decoded.Length).IsEqualTo(1);
                await Assert.That(decoded.Fields.SequenceEqual(source.Fields)).IsTrue();
                var value = decoded.GetValue(0, 0);
                var original = source.GetValue(offset, 0);
                if (original is byte[] binary)
                {
                    await Assert.That(((byte[])value!).SequenceEqual(binary)).IsTrue();
                }
                else
                {
                    await Assert.That(value).IsEqualTo(original);
                }

                offset++;
            }
        }

        await Assert.That(offset).IsEqualTo(rows);
    }
}
