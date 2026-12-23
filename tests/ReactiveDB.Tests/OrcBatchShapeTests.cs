// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks projected batch shape and retained column ownership.</summary>
public sealed class OrcBatchShapeTests
{
    /// <summary>Rows in each independently encoded stripe.</summary>
    private const int StripeRows = 2;

    /// <summary>Number of fixture stripes.</summary>
    private const int StripeCount = 3;

    /// <summary>Checks request-order fields, option snapshots and invalid column ordinals.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProjectionOrderAndSnapshot()
    {
        await using var stream = Fixture();
        string[] names = ["V", "v"];
        var batches = OrcFile.ReadBatchesAsync(stream, new OrcReadOptions { Columns = names }, CancellationToken.None);
        names[0] = "missing";
        var all = await batches.ToArrayAsync();
        await Assert.That(all.Length).IsGreaterThan(0);
        var first = all[0];
        await Assert.That(first.FieldNames.SequenceEqual(["V", "v"])).IsTrue();
        await Assert.That(first.GetColumn(0).Span[0]).IsEqualTo((long)StripeCount);
        await Assert.That(first.GetColumn(1).Span[0]).IsEqualTo(1L);
        await Assert.That(() => first.GetColumn(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => first.GetColumn(first.FieldNames.Count)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Retains earlier batch memory and absolute offsets after subsequent reads and disposal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RetainedColumnsAcrossBatches()
    {
        await using var stream = Fixture();
        const long firstRetained = 2;
        ReadOnlyMemory<object?> retained;
        await using (var cursor = OrcFile.ReadBatchesAsync(stream, new OrcReadOptions { Offset = 1 }, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            var first = cursor.Current;
            await Assert.That(first.Offset).IsEqualTo(1UL);
            retained = first.GetColumn(0);
            await Assert.That(retained.Length).IsEqualTo(first.RowCount);
            await Assert.That(retained.Span[0]).IsEqualTo(firstRetained);
            var offset = first.Offset + (ulong)first.RowCount;
            var later = 0;
            while (await cursor.MoveNextAsync())
            {
                var batch = cursor.Current;
                await Assert.That(batch.Offset).IsEqualTo(offset);
                await Assert.That(batch.GetColumn(0).Length).IsEqualTo(batch.RowCount);
                offset += (ulong)batch.RowCount;
                later++;
                await Assert.That(retained.Span[0]).IsEqualTo(firstRetained);
            }

            await Assert.That(later).IsGreaterThan(0);
            await Assert.That(offset).IsEqualTo((ulong)(StripeRows * StripeCount));
        }

        await Assert.That(retained.Span[0]).IsEqualTo(firstRetained);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Builds three two-row stripes containing distinct case-sensitive integer columns.</summary>
    /// <returns>A seekable independent ORC wire fixture.</returns>
    private static MemoryStream Fixture()
    {
        const int multiplier = 2;
        const byte literalRun = 0xfe;
        const int dataBytes = 6;
        byte[] stripeFooter = [0x0a, 0x06, 0x08, 0x01, 0x10, 0x01, 0x18, 0x03,
            0x0a, 0x06, 0x08, 0x01, 0x10, 0x02, 0x18, 0x03,
            0x12, 0x02, 0x08, 0x00, 0x12, 0x02, 0x08, 0x00, 0x12, 0x02, 0x08, 0x00];
        var file = new MemoryStream();
        file.Write("ORC"u8);
        using var footer = new MemoryStream();
        for (var stripe = 0; stripe < StripeCount; stripe++)
        {
            var offset = checked((byte)file.Position);
            var value = 1 + (stripe * StripeRows);
            file.Write([literalRun, (byte)(value * multiplier), (byte)((value + 1) * multiplier)]);
            file.Write([literalRun, (byte)((value + StripeCount - 1) * multiplier), (byte)((value + StripeCount) * multiplier)]);
            file.Write(stripeFooter);
            byte[] descriptor = [0x08, offset, 0x10, 0x00, 0x18, dataBytes, 0x20, (byte)stripeFooter.Length, 0x28, StripeRows];
            footer.WriteByte(0x1a);
            footer.WriteByte((byte)descriptor.Length);
            footer.Write(descriptor);
        }

        byte[] types = [0x22, 0x0c, 0x08, 0x0c, 0x10, 0x01, 0x10, 0x02, 0x1a, 0x01, 0x76, 0x1a, 0x01, 0x56,
            0x22, 0x02, 0x08, 0x04, 0x22, 0x02, 0x08, 0x04, 0x30, StripeRows * StripeCount];
        footer.Write(types);
        file.Write(footer.ToArray());
        byte[] postscript = [0x08, (byte)footer.Length, 0x10, 0x00, 0x22, 0x02, 0x00, 0x0c];
        file.Write(postscript);
        file.WriteByte((byte)postscript.Length);
        file.Position = 0;
        return file;
    }
}
