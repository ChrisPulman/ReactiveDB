// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lazy stripe decoding and early batch-reader disposal.</summary>
public sealed class OrcBatchLazyTests
{
    /// <summary>Number of rows in each independently encoded stripe.</summary>
    private const int StripeRows = 2;

    /// <summary>Yields the valid first stripe before decoding a malformed second stripe.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CorruptSecondStripeFailsAfterFirstBatch()
    {
        await using var stream = CreateFile(1);
        await using var cursor = OrcFile.ReadBatchesAsync(stream).GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current.RowCount).IsEqualTo(StripeRows);
        const int second = 2;
        await Assert.That(cursor.Current.GetColumn(0).Span[0]).IsEqualTo(1);
        await Assert.That(cursor.Current.GetColumn(0).Span[1]).IsEqualTo(second);
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<FormatException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Disposes after the first batch without touching corrupt later data.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EarlyDisposalAvoidsCorruptSecondStripe()
    {
        await using var stream = CreateFile(1);
        await using (var cursor = OrcFile.ReadBatchesAsync(stream).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.RowCount).IsEqualTo(StripeRows);
            await Assert.That(cursor.Current.Offset).IsEqualTo(0UL);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Builds three two-row integer stripes using protobuf wire fields.</summary>
    /// <param name="malformedStripe">Optional stripe with a truncated integer run.</param>
    /// <returns>A seekable ORC container.</returns>
    private static MemoryStream CreateFile(int malformedStripe = -1)
    {
        const int stripeCount = 3;
        const int firstValue = 1;
        const int zigzagMultiplier = 2;
        const byte literalRun = 0xfe;
        byte[] stripeFooter = [0x0a, 0x06, 0x08, 0x01, 0x10, 0x01, 0x18, 0x03, 0x12, 0x02, 0x08, 0x00, 0x12, 0x02, 0x08, 0x00];
        var file = new MemoryStream();
        file.Write("ORC"u8);
        using var footer = new MemoryStream();
        for (var index = 0; index < stripeCount; index++)
        {
            var offset = checked((byte)file.Position);
            var value = firstValue + (index * StripeRows);
            file.Write(index == malformedStripe ? new byte[] { literalRun, 0x80, 0x80 } : new byte[] { literalRun, (byte)(value * zigzagMultiplier), (byte)((value + 1) * zigzagMultiplier) });
            file.Write(stripeFooter);
            byte[] descriptor = [0x08, offset, 0x10, 0x00, 0x18, 0x03, 0x20, (byte)stripeFooter.Length, 0x28, StripeRows];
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
        file.Position = 0;
        return file;
    }
}
