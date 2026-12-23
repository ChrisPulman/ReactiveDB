// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks batch offsets and row windows across ORC stripes.</summary>
public sealed class OrcBatchWindowTests
{
    /// <summary>Number of rows in each fixture stripe.</summary>
    private const int StripeRows = 2;

    /// <summary>Windows preserve absolute positions and values at stripe boundaries.</summary>
    /// <param name="offset">Number of rows to skip.</param>
    /// <param name="limit">Maximum number of rows.</param>
    /// <param name="expectedBatches">Expected offset and row count pairs.</param>
    /// <param name="expectedValues">Expected integer values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0L, long.MaxValue, "0:2,2:2,4:2", "1,2,3,4,5,6")]
    [Arguments(1L, 3L, "1:1,2:2", "2,3,4")]
    [Arguments(2L, 2L, "2:2", "3,4")]
    [Arguments(2L, 3L, "2:2,4:1", "3,4,5")]
    [Arguments(4L, 1L, "4:1", "5")]
    [Arguments(5L, long.MaxValue, "5:1", "6")]
    [Arguments(1L, long.MaxValue, "1:1,2:2,4:2", "2,3,4,5,6")]
    [Arguments(0L, 0L, "", "")]
    [Arguments(6L, 2L, "", "")]
    [Arguments(long.MaxValue, long.MaxValue, "", "")]
    public async Task ReadsWindow(long offset, long limit, string expectedBatches, string expectedValues)
    {
        await using var stream = CreateFile();
        var options = new OrcReadOptions { Offset = offset, Limit = limit };
        var batches = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ToArrayAsync();
        var ranges = new List<string>();
        var values = new List<object?>();
        foreach (var batch in batches)
        {
            ranges.Add($"{batch.Offset}:{batch.RowCount}");
            await Assert.That(batch.FieldNames.Count).IsEqualTo(1);
            await Assert.That(batch.FieldNames[0]).IsEqualTo("v");
            var column = batch.GetColumn(0).ToArray();
            await Assert.That(column.Length).IsEqualTo(batch.RowCount);
            values.AddRange(column);
        }

        await Assert.That(string.Join(",", ranges)).IsEqualTo(expectedBatches);
        await Assert.That(string.Join(",", values)).IsEqualTo(expectedValues);
    }

    /// <summary>Builds three independently encoded two-row integer stripes.</summary>
    /// <returns>A seekable ORC container.</returns>
    private static MemoryStream CreateFile()
    {
        const int stripeCount = 3;
        const int zigzagMultiplier = 2;
        const byte literalRun = 0xfe;
        byte[] stripeFooter = [0x0a, 0x06, 0x08, 0x01, 0x10, 0x01, 0x18, 0x03, 0x12, 0x02, 0x08, 0x00, 0x12, 0x02, 0x08, 0x00];
        var file = new MemoryStream();
        file.Write("ORC"u8);
        using var footer = new MemoryStream();
        for (var index = 0; index < stripeCount; index++)
        {
            var offset = checked((byte)file.Position);
            var value = 1 + (index * StripeRows);
            byte[] data = [literalRun, (byte)(value * zigzagMultiplier), (byte)((value + 1) * zigzagMultiplier)];
            file.Write(data);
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
