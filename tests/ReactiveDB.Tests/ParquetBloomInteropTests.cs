// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Checks independently specified Bloom wire bytes and column chunk boundaries.</summary>
public sealed class ParquetBloomInteropTests
{
    /// <summary>Number of bytes in one split-block filter.</summary>
    private const int BlockBytes = 32;

    /// <summary>Compact header for a 32-byte split-block, xxHash, uncompressed Bloom filter.</summary>
    private const string ExpectedHeader = "15401C1C00001C1C00001C1C000000";

    /// <summary>Compact filter header length.</summary>
    private const int HeaderBytes = 15;

    /// <summary>Trailing footer length and magic bytes.</summary>
    private const int TrailerBytes = 8;

    /// <summary>File magic byte count.</summary>
    private const int MagicBytes = 4;

    /// <summary>Rows in each group.</summary>
    private const int GroupSize = 2;

    /// <summary>Number of output row groups and columns per group.</summary>
    private const int GroupCount = 2;

    /// <summary>Footer row groups field.</summary>
    private const int GroupsField = 4;

    /// <summary>Row group column chunks field.</summary>
    private const int ColumnsField = 1;

    /// <summary>Column chunk metadata field.</summary>
    private const int MetadataField = 3;

    /// <summary>Column metadata total compressed page bytes field.</summary>
    private const int CompressedSizeField = 7;

    /// <summary>Column metadata data-page offset field.</summary>
    private const int DataOffsetField = 9;

    /// <summary>Column metadata Bloom offset field.</summary>
    private const int BloomOffsetField = 14;

    /// <summary>Column metadata Bloom serialized length field.</summary>
    private const int BloomLengthField = 15;

    /// <summary>Page header compressed payload length field.</summary>
    private const int PageCompressedSizeField = 3;

    /// <summary>Verifies each footer reference, serialized header and compressed page boundary.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BloomHeadersAndOffsetsAreIndependentOfPageSizesAsync()
    {
        const long firstWide = 11;
        const long secondWide = 12;
        const int third = 3;
        const int fourth = 4;
        const long fourthWide = 14;
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["x"] = 1, ["y"] = firstWide },
            new Dictionary<string, object?> { ["x"] = null, ["y"] = secondWide },
            new Dictionary<string, object?> { ["x"] = third, ["y"] = null },
            new Dictionary<string, object?> { ["x"] = fourth, ["y"] = fourthWide },
        ];
        var schema = new Dictionary<string, Type> { ["x"] = typeof(int), ["y"] = typeof(long) };
        var options = new ParquetWriteOptions { RowGroupSize = GroupSize, BloomFilterBytes = BlockBytes };
        await using var stream = new MemoryStream();
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, options, CancellationToken.None);
        var bytes = stream.ToArray();
        var footerStart = bytes.Length - TrailerBytes
            - BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - TrailerBytes));
        var cursor = footerStart;
        var footer = ParquetCompact.Read(bytes, ref cursor);
        await Assert.That(cursor).IsEqualTo(bytes.Length - TrailerBytes);
        var groups = (List<object>)footer[GroupsField];
        await Assert.That(groups.Count).IsEqualTo(GroupCount);
        long nextPage = MagicBytes;
        foreach (var groupValue in groups)
        {
            var columns = (List<object>)((Dictionary<int, object>)groupValue)[ColumnsField];
            await Assert.That(columns.Count).IsEqualTo(GroupCount);
            foreach (var columnValue in columns)
            {
                var detail = (Dictionary<int, object>)((Dictionary<int, object>)columnValue)[MetadataField];
                var pageOffset = (long)detail[DataOffsetField];
                var compressedSize = (long)detail[CompressedSizeField];
                var bloomOffset = (long)detail[BloomOffsetField];
                var bloomLength = (int)detail[BloomLengthField];
                await Assert.That(pageOffset).IsEqualTo(nextPage);
                await Assert.That(bloomLength).IsEqualTo(HeaderBytes + BlockBytes);
                await Assert.That(bloomOffset).IsEqualTo(pageOffset + compressedSize);
                await Assert.That(bloomOffset + bloomLength <= footerStart).IsTrue();
                var header = Convert.ToHexString(bytes, checked((int)bloomOffset), HeaderBytes);
                await Assert.That(header).IsEqualTo(ExpectedHeader);

                var pageCursor = checked((int)pageOffset);
                var page = ParquetCompact.Read(bytes, ref pageCursor);
                var pagePayloadBytes = (int)page[PageCompressedSizeField];
                await Assert.That(compressedSize).IsEqualTo(pageCursor - pageOffset + pagePayloadBytes);
                nextPage = bloomOffset + bloomLength;
            }
        }

        await Assert.That(nextPage).IsEqualTo((long)footerStart);
    }
}
