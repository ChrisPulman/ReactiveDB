// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the bitmap decoder through both lakehouse formats.</summary>
public sealed class DeletionBitmapTests
{
    /// <summary>Delta format name.</summary>
    private const string Delta = "delta";

    /// <summary>Iceberg format name.</summary>
    private const string Iceberg = "iceberg";

    /// <summary>Four containers with one single-value run each.</summary>
    private const string EmptyRuns = "010000000000010000000000010000000000010000000000";

    /// <summary>Rows in a small data file.</summary>
    private const int RowCount = 40;

    /// <summary>Bitmap identifier.</summary>
    private const string Magic = "D1D33964";

    /// <summary>One bitmap with key zero.</summary>
    private const string One = "010000000000000000000000";

    /// <summary>One sorted container that marks row 3.</summary>
    private const string Row3 = "3A3000000100000000000000100000000300";

    /// <summary>Bitmaps that an independent implementation wrote remove the documented rows.</summary>
    /// <param name="format">Lakehouse format.</param>
    /// <param name="name">Bitmap file.</param>
    /// <param name="cardinality">Marked rows.</param>
    /// <param name="expected">Expected positions, or null when the bitmap marks rows after the end.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Delta, "empty", 0, "[]")]
    [Arguments(Iceberg, "empty", 0, "[]")]
    [Arguments(Delta, "small-alternating-values", 5, "[1,3,5,7,9]")]
    [Arguments(Iceberg, "small-alternating-values", 5, "[1,3,5,7,9]")]
    [Arguments(Delta, "small-and-large-values", 4, null)]
    [Arguments(Iceberg, "small-and-large-values", 4, null)]
    [Arguments(Delta, "all-container-types", 132_561, null)]
    [Arguments(Iceberg, "all-container-types", 132_561, null)]
    [Arguments(Delta, "all-container-types", 132_560, null)]
    public async Task ReadsIndependentBitmaps(string format, string name, long cardinality, string? expected)
    {
        var frame = (await LakehouseFixture.OpenAsync("IcebergV3", "bitmaps")).Files[$"{name}-position-index.bin"];

        if (expected is null)
        {
            await Assert.That(async () => await DeletionBitmapFixture.DeletedAsync(format, frame, cardinality, RowCount)).Throws<FormatException>();
        }
        else
        {
            var deleted = await DeletionBitmapFixture.DeletedAsync(format, frame, cardinality, RowCount);
            await Assert.That($"[{string.Join(',', deleted)}]").IsEqualTo(expected);
        }
    }

    /// <summary>Run containers and mixed containers mark the rows of their layout.</summary>
    /// <param name="format">Lakehouse format.</param>
    /// <param name="bitmap">Bitmap in hexadecimal digits.</param>
    /// <param name="expected">Expected positions.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Delta, Row3, "3")]
    [Arguments(Iceberg, Row3, "3")]
    [Arguments(Delta, "3B300000010000030002000300010009000100", "3,4,9,10")]
    [Arguments(Iceberg, "3B300000010000030002000300010009000100", "3,4,9,10")]
    [Arguments(Delta, "3B300000000000010005000700", "5,7")]
    [Arguments(Iceberg, "3B300000000000010005000700", "5,7")]
    public async Task ReadsContainers(string format, string bitmap, string expected)
    {
        var deleted = await DeletionBitmapFixture.DeletedAsync(format, Frame(One + bitmap), expected.Split(',').Length, RowCount);

        await Assert.That(string.Join(',', deleted)).IsEqualTo(expected);
    }

    /// <summary>Dense containers and run containers with offsets reach rows beyond the first container.</summary>
    /// <param name="format">Lakehouse format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Delta)]
    [Arguments(Iceberg)]
    public async Task ReadsLargeBitmaps(string format)
    {
        const int marked = 6000;
        const int containerRange = 65_536;
        const int denseSize = 8192;
        const int byteBits = 8;
        const int containerCount = 4;
        const int digitsPerByte = 2;
        const int secondRun = 2;
        var dense = $"{One}3A3000000100000000006F1710000000{new string('F', marked / byteBits * digitsPerByte)}{new string('0', (denseSize - (marked / byteBits)) * digitsPerByte)}";
        var deleted = await DeletionBitmapFixture.DeletedAsync(format, Frame(dense), marked, marked + 1);
        await Assert.That(deleted.Length).IsEqualTo(marked);
        await Assert.That(deleted[^1]).IsEqualTo(marked - 1);

        const string runs = $"{One}3B3003000F00000000010000000200000003000000250000002B0000003100000037000000{EmptyRuns}";
        deleted = await DeletionBitmapFixture.DeletedAsync(format, Frame(runs), containerCount, (containerRange * (containerCount - 1)) + 1);
        await Assert.That(deleted).IsEquivalentTo([0, containerRange, containerRange * secondRun, containerRange * (containerCount - 1)]);
    }

    /// <summary>Every inconsistent bitmap is an error in both formats.</summary>
    /// <param name="data">Bitmap data in hexadecimal digits.</param>
    /// <param name="cardinality">Declared cardinality.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"D1D33965{One}{Row3}", 1, "portable 64-bit")]
    [Arguments("D1D3", 1, "truncated")]
    [Arguments($"{Magic}020000000000000000000000{Row3}00000000{Row3}", 2, "ascending")]
    [Arguments($"{Magic}010000000000000000000080{Row3}", 1, "ascending")]
    [Arguments($"{Magic}FFFFFFFFFFFFFFFF", 0, "declaration")]
    [Arguments($"{Magic}FFFFFFFFFFFFFF7F", 0, "truncated")]
    [Arguments($"{Magic}{One}{Row3}00", 1, "declaration")]
    [Arguments($"{Magic}{One}{Row3}", 2, "declaration")]
    [Arguments($"{Magic}{One}39300000", 1, "cookie")]
    [Arguments($"{Magic}{One}3A30000001000100", 1, "too many containers")]
    [Arguments($"{Magic}{One}3A300000FFFFFFFF", 1, "too many containers")]
    [Arguments($"{Magic}{One}3A30000000000100", 1, "truncated")]
    [Arguments($"{Magic}{One}3A3000000100000000000000110000000300", 1, "declared order")]
    [Arguments($"{Magic}{One}3A300000020000000000000000000000180000001A00000003000300", 2, "declared order")]
    [Arguments($"{Magic}{One}3A30000001000000000001001000000005000300", 2, "unordered")]
    [Arguments($"{Magic}{One}3A3000000100000000000100100000000500", 2, "truncated")]
    [Arguments($"{Magic}{One}3B300000010000010002000300000003000000", 2, "unordered")]
    [Arguments($"{Magic}{One}3B30000001000001000100FFFF0100", 2, "unordered")]
    [Arguments($"{Magic}{One}3B3000000100000100010003000000", 2, "unordered")]
    public async Task RejectsInvalidBitmap(string data, long cardinality, string message)
    {
        var frame = DeletionBitmapFixture.Frame(Convert.FromHexString(data));
        foreach (var format in new[] { Delta, Iceberg })
        {
            await Assert.That(async () => await DeletionBitmapFixture.DeletedAsync(format, frame, cardinality, RowCount)).Throws<FormatException>().WithMessageContaining(message);
        }
    }

    /// <summary>A dense container must have as many bits as its header declares.</summary>
    /// <param name="format">Lakehouse format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Delta)]
    [Arguments(Iceberg)]
    public async Task RejectsDenseCardinality(string format)
    {
        const int denseDigits = 16_384;
        const int declared = 4097;
        var frame = Frame($"{One}3A300000010000000000001010000000{new string('0', denseDigits)}");

        await Assert.That(async () => await DeletionBitmapFixture.DeletedAsync(format, frame, declared, RowCount)).Throws<FormatException>().WithMessageContaining("unordered");
    }

    /// <summary>A changed length or checksum is found before the bitmap is read.</summary>
    /// <param name="format">Lakehouse format.</param>
    /// <param name="fromEnd">Whether the last byte changes.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Delta, false, "length")]
    [Arguments(Iceberg, false, "length")]
    [Arguments(Delta, true, "checksum")]
    [Arguments(Iceberg, true, "checksum")]
    public async Task RejectsDamagedFrame(string format, bool fromEnd, string message)
    {
        var frame = Frame(One + Row3);
        frame[fromEnd ? ^1 : 0] ^= 1;

        await Assert.That(async () => await DeletionBitmapFixture.DeletedAsync(format, frame, 1, RowCount)).Throws<FormatException>().WithMessageContaining(message);
    }

    /// <summary>Frames a bitmap after the identifier.</summary>
    /// <param name="content">Bitmap in hexadecimal digits.</param>
    /// <returns>The frame.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] Frame(string content) => DeletionBitmapFixture.Frame(Convert.FromHexString(Magic + content));
}
