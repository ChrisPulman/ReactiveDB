// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks wide schemas force independently framed multiblock stripe and file footers.</summary>
public sealed class OrcCompressedFooterTests
{
    /// <summary>Wide schema size.</summary>
    private const int ColumnCount = 512;

    /// <summary>Minimum compression block size.</summary>
    private const int BlockSize = 1024;

    /// <summary>All compressed codecs preserve every column across multiblock footer boundaries.</summary>
    /// <param name="compression">Writer compression codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcCompression.Zlib)]
    [Arguments(OrcCompression.Snappy)]
    [Arguments(OrcCompression.Lzo)]
    [Arguments(OrcCompression.Lz4)]
    [Arguments(OrcCompression.Zstandard)]
    public async Task WideFootersRoundTripAsync(OrcCompression compression)
    {
        var columns = new OrcColumn[ColumnCount];
        var values = new object?[ColumnCount];
        for (var index = 0; index < columns.Length; index++)
        {
            var suffix = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            columns[index] = new($"column_{suffix}_with_distinct_name_and_metadata", OrcColumnKind.Int);
            values[index] = index;
        }

        object?[][] input = [values];
        await using var stream = new MemoryStream();
        var options = new OrcWriteOptions { Compression = compression, BlockSize = BlockSize, StripeRows = 1 };
        await OrcFile.WriteAsync(stream, columns, input.ToAsyncEnumerable(), options, CancellationToken.None);
        var bytes = stream.ToArray();
        var metadata = OrcFile.ReadMetadata(bytes);
        await Assert.That(metadata.Types[0].FieldNames.Count).IsEqualTo(ColumnCount);
        var stripe = metadata.Stripes[0];
        var footerStart = checked((int)(stripe.Offset + stripe.IndexLength + stripe.DataLength));
        var footerLength = checked((int)stripe.FooterLength);
        await Assert.That(CountBlocks(bytes.AsSpan(footerStart, footerLength))).IsGreaterThan(1);
        var fileFooterStart = footerStart + footerLength;
        var postscriptStart = bytes.Length - bytes[^1] - 1;
        await Assert.That(CountBlocks(bytes.AsSpan(fileFooterStart, postscriptStart - fileFooterStart))).IsGreaterThan(1);
        stream.Position = 0;
        var row = await OrcFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(ColumnCount);
        for (var index = 0; index < columns.Length; index++)
        {
            await Assert.That(metadata.Types[0].FieldNames[index]).IsEqualTo(columns[index].Name);
            await Assert.That(row[columns[index].Name]).IsEqualTo(index);
        }
    }

    /// <summary>Counts standard three-byte ORC compression frames without depending on codec contents.</summary>
    /// <param name="bytes">Framed compressed footer.</param>
    /// <returns>Number of complete blocks.</returns>
    private static int CountBlocks(ReadOnlySpan<byte> bytes)
    {
        const int headerSize = 3;
        const int secondShift = 8;
        const int thirdShift = 16;
        var offset = 0;
        var count = 0;
        while (offset < bytes.Length)
        {
            var header = bytes[offset] | (bytes[offset + 1] << secondShift) | (bytes[offset + headerSize - 1] << thirdShift);
            offset += headerSize + (header >> 1);
            count++;
        }

        return offset == bytes.Length ? count : 0;
    }
}
