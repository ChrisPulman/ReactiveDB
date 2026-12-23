// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical reads made by projected ORC batches.</summary>
public sealed class OrcBatchIoTests
{
    /// <summary>ORC struct type kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer type kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>ORC row index stream kind.</summary>
    private const int RowIndexKind = 6;

    /// <summary>Number of bytes in each fixture stream.</summary>
    private const int Pair = 2;

    /// <summary>Start of the first selected column stream.</summary>
    private const long FirstOffset = 5L;

    /// <summary>Start of the last selected column stream.</summary>
    private const long LastOffset = 9L;

    /// <summary>Number of rows per stripe in the window fixture.</summary>
    private const int StripeRows = 2;

    /// <summary>First selected value in the middle stripe.</summary>
    private const int FirstWindowValue = 3;

    /// <summary>Second selected value in the middle stripe.</summary>
    private const int SecondWindowValue = 4;

    /// <summary>Reads selected streams in requested output order without reading intervening bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsIndexAndUnselectedColumn()
    {
        const int bodyLength = 8;
        await using var fixture = OrcFixture.Create(
            1,
            [(StructKind, [1, Pair, IntegerKind], ["a", "excluded", "b"]), (IntegerKind, [], []), (IntegerKind, [], []), (IntegerKind, [], [])],
            [(1, RowIndexKind, [0x11, 0x22]), (1, 1, [0xff, 0x02]), (Pair, 1, [0xff, 0x04]), (IntegerKind, 1, [0xff, 0x06])],
            [(0, 0), (0, 0), (0, 0), (0, 0)],
            indexLength: Pair);
        await using var stream = new CountingStream(fixture.ToArray(), [(IntegerKind, IntegerKind + bodyLength)]);
        var batches = await OrcFile.ReadBatchesAsync(stream, new OrcReadOptions { Columns = ["b", "a"] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        await Assert.That(batches[0].RowCount).IsEqualTo(1);
        await Assert.That(batches[0].GetColumn(0).ToArray()[0]).IsEqualTo((object)IntegerKind);
        await Assert.That(batches[0].GetColumn(1).ToArray()[0]).IsEqualTo((object)1);
        await Assert.That(stream.BodyReads.Count).IsEqualTo(Pair);
        await Assert.That(stream.BodyReads[0]).IsEqualTo((FirstOffset, Pair));
        await Assert.That(stream.BodyReads[1]).IsEqualTo((LastOffset, Pair));
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Empty projection preserves row count without reading any column payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyProjectionSkipsPayload()
    {
        await using var fixture = OrcFixture.Single(IntegerKind, 1, [0xff, 0x02]);
        await using var stream = new CountingStream(fixture.ToArray(), [(IntegerKind, IntegerKind + Pair)]);
        var batches = await OrcFile.ReadBatchesAsync(stream, new OrcReadOptions { Columns = [] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        await Assert.That(batches[0].RowCount).IsEqualTo(1);
        await Assert.That(stream.BodyReads.Count).IsEqualTo(0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Skips stripe data outside the requested row window.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsStripesOutsideWindow()
    {
        var (bytes, offsets) = MultiStripe();
        var ranges = new (long Start, long End)[offsets.Length];
        for (var index = 0; index < offsets.Length; index++)
        {
            ranges[index] = (offsets[index], offsets[index] + IntegerKind);
        }

        await using var stream = new CountingStream(bytes, ranges);
        var options = new OrcReadOptions { Columns = ["v"], Offset = StripeRows, Limit = StripeRows };
        var batches = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ToArrayAsync();
        var values = new List<object?>();
        var count = 0;
        foreach (var batch in batches)
        {
            count += batch.RowCount;
            values.AddRange(batch.GetColumn(0).ToArray());
        }

        object?[] expected = [FirstWindowValue, SecondWindowValue];
        await Assert.That(count).IsEqualTo(StripeRows);
        await Assert.That(values).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(stream.BodyReads.Count).IsEqualTo(1);
        await Assert.That(stream.BodyReads[0]).IsEqualTo((offsets[1], IntegerKind));
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Builds three independent two-row ORC stripes with literal integer runs.</summary>
    /// <returns>Container bytes and stripe body offsets.</returns>
    private static (byte[] Bytes, long[] Offsets) MultiStripe()
    {
        const int stripeCount = 3;
        const byte literalRun = 0xfe;
        byte[] stripeFooter = [0x0a, 0x06, 0x08, 0x01, 0x10, 0x01, 0x18, 0x03, 0x12, 0x02, 0x08, 0x00, 0x12, 0x02, 0x08, 0x00];
        using var file = new MemoryStream();
        using var footer = new MemoryStream();
        file.Write("ORC"u8);
        var offsets = new long[stripeCount];
        for (var index = 0; index < stripeCount; index++)
        {
            offsets[index] = file.Position;
            var value = 1 + (index * StripeRows);
            file.Write([literalRun, (byte)(value * Pair), (byte)((value + 1) * Pair)]);
            file.Write(stripeFooter);
            byte[] descriptor = [0x08, checked((byte)offsets[index]), 0x10, 0x00, 0x18, IntegerKind, 0x20, (byte)stripeFooter.Length, 0x28, StripeRows];
            footer.WriteByte(0x1a);
            footer.WriteByte((byte)descriptor.Length);
            footer.Write(descriptor);
        }

        byte[] types = [0x22, 0x07, 0x08, 0x0c, 0x10, 0x01, 0x1a, 0x01, 0x76, 0x22, 0x02, 0x08, 0x03, 0x30, StripeRows * stripeCount];
        footer.Write(types);
        file.Write(footer.ToArray());
        byte[] postscript = [0x08, (byte)footer.Length, 0x10, 0x00, 0x22, 0x02, 0x00, 0x0c];
        file.Write(postscript);
        file.WriteByte((byte)postscript.Length);
        return (file.ToArray(), offsets);
    }

    /// <summary>Records every requested read that intersects a stripe body.</summary>
    /// <param name="bytes">ORC container bytes.</param>
    /// <param name="ranges">Half-open stripe-body ranges.</param>
    private sealed class CountingStream(byte[] bytes, (long Start, long End)[] ranges) : MemoryStream(bytes, writable: false)
    {
        /// <summary>Gets reads overlapping at least one body range.</summary>
        internal List<(long Offset, int Length)> BodyReads { get; } = [];

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            foreach (var (start, end) in ranges)
            {
                if (Position >= end || Position + buffer.Length <= start)
                {
                    continue;
                }

                BodyReads.Add((Position, buffer.Length));
                break;
            }

            return base.ReadAsync(buffer, cancellationToken);
        }
    }
}
