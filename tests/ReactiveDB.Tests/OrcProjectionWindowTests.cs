// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row windows across independently encoded ORC stripes.</summary>
public sealed class OrcProjectionWindowTests
{
    /// <summary>Rows per stripe.</summary>
    private const int StripeRows = 2;

    /// <summary>Checks windows crossing, touching, and exceeding stripe boundaries.</summary>
    /// <param name="offset">Rows skipped.</param>
    /// <param name="limit">Maximum returned rows.</param>
    /// <param name="expected">Expected values.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(1L, 3L, "2,3,4")]
    [Arguments(2L, 2L, "3,4")]
    [Arguments(6L, 2L, "")]
    [Arguments(long.MaxValue, long.MaxValue, "")]
    [Arguments(1L, long.MaxValue, "2,3,4,5,6")]
    public async Task ReadsWindow(long offset, long limit, string expected)
    {
        await using var stream = CreateFile();
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Offset = offset, Limit = limit }, CancellationToken.None).ToArrayAsync();
        var values = new List<object?>();
        foreach (var row in rows)
        {
            values.Add(row["v"]);
        }

        await Assert.That(string.Join(",", values)).IsEqualTo(expected);
    }

    /// <summary>Skips malformed column data in an excluded stripe.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SkipsMalformedStripe()
    {
        await using var stream = CreateFile(0);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Offset = StripeRows, Limit = null }, CancellationToken.None).ToArrayAsync();
        var values = new List<object?>();
        foreach (var row in rows)
        {
            values.Add(row["v"]);
        }

        await Assert.That(string.Join(",", values)).IsEqualTo("3,4,5,6");
    }

    /// <summary>Stops before decoding a malformed later stripe.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StopsBeforeMalformedStripe()
    {
        await using var stream = CreateFile(1);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Offset = 0L, Limit = StripeRows }, CancellationToken.None).ToArrayAsync();
        var values = new List<object?>();
        foreach (var row in rows)
        {
            values.Add(row["v"]);
        }

        await Assert.That(string.Join(",", values)).IsEqualTo("1,2");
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
