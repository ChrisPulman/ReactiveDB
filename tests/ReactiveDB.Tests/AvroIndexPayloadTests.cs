// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that indexing skips block payload validation until the affected block is selected.</summary>
public sealed class AvroIndexPayloadTests
{
    /// <summary>The original number of records.</summary>
    private const int RecordCount = 5;

    /// <summary>The number of rows in each full block.</summary>
    private const int BlockRows = 2;

    /// <summary>The number of encoded blocks.</summary>
    private const int BlockCount = 3;

    /// <summary>The unaffected block after the damaged first block.</summary>
    private const int UnaffectedBlock = 1;

    /// <summary>The fixture record field.</summary>
    private const string Id = "id";

    /// <summary>A damaged Snappy checksum does not prevent indexing but is rejected by selected payload reads.</summary>
    /// <param name="logical">Whether to use the logical reader.</param>
    /// <param name="range">Whether to select records through a range rather than a block.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task SnappyChecksumDeferred(bool logical, bool range)
    {
        await using var original = await AvroIndexFixture.OpenAsync(AvroCodec.Snappy);
        var cleanIndex = await AvroFile.ReadIndexAsync(original, CancellationToken.None);
        var first = cleanIndex.Blocks[0];
        var bytes = original.ToArray();
        var checksumByte = checked((int)(first.PayloadOffset + first.PayloadLength - 1));
        bytes[checksumByte] ^= 1;
        await using var corrupted = new MemoryStream(bytes, writable: false);
        var index = await AvroFile.ReadIndexAsync(corrupted, CancellationToken.None);
        await Assert.That(index.RecordCount).IsEqualTo((long)RecordCount);
        await Assert.That(index.Blocks.Count).IsEqualTo(BlockCount);
        await Assert.That(index.Codec).IsEqualTo(AvroCodec.Snappy);
        await AssertSelectedFailureAsync(corrupted, index, logical, range);
    }

    /// <summary>A reduced block count is indexed without decoding and rejected when remaining bytes are discovered.</summary>
    /// <param name="logical">Whether to use the logical reader.</param>
    /// <param name="range">Whether to select records through a range rather than a block.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task UncompressedTrailingBytesDeferred(bool logical, bool range)
    {
        await using var original = await AvroIndexFixture.OpenAsync();
        var cleanIndex = await AvroFile.ReadIndexAsync(original, CancellationToken.None);
        var bytes = original.ToArray();
        var countOffset = checked((int)cleanIndex.Blocks[0].Offset);
        await Assert.That(bytes[countOffset]).IsEqualTo((byte)(BlockRows << 1));
        const byte oneRecord = 2;
        bytes[countOffset] = oneRecord;
        await using var corrupted = new MemoryStream(bytes, writable: false);
        var index = await AvroFile.ReadIndexAsync(corrupted, CancellationToken.None);
        await Assert.That(index.RecordCount).IsEqualTo((long)(RecordCount - 1));
        await Assert.That(index.Blocks.Count).IsEqualTo(BlockCount);
        await Assert.That(index.Blocks[0].RecordCount).IsEqualTo(1);
        await Assert.That(index.Blocks[0].PayloadLength).IsEqualTo(cleanIndex.Blocks[0].PayloadLength);
        await AssertSelectedFailureAsync(corrupted, index, logical, range);
    }

    /// <summary>Checks selected corruption and subsequent unaffected reads without closing the caller stream.</summary>
    /// <param name="stream">Workbook-independent corrupted Avro container.</param>
    /// <param name="index">Index successfully created from the corrupted container.</param>
    /// <param name="logical">Whether to apply logical conversions.</param>
    /// <param name="range">Whether to read the complete declared first block as a range.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertSelectedFailureAsync(Stream stream, AvroFileIndex index, bool logical, bool range)
    {
        var selected = (logical, range) switch
        {
            (false, false) => AvroFile.ReadBlockAsync(stream, index, 0, CancellationToken.None),
            (true, false) => AvroFile.ReadBlockLogicalAsync(stream, index, 0, CancellationToken.None),
            (false, true) => AvroFile.ReadRangeAsync(stream, index, 0, index.Blocks[0].RecordCount, CancellationToken.None),
            (true, true) => AvroFile.ReadRangeLogicalAsync(stream, index, 0, index.Blocks[0].RecordCount, CancellationToken.None),
        };
        await Assert.That(async () => await selected.ToArrayAsync(CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
        var rows = await AvroFile.ReadBlockAsync(stream, index, UnaffectedBlock, CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(rows.Length).IsEqualTo(BlockRows);
        await Assert.That(rows[0][Id]).IsEqualTo(BlockRows);
        await Assert.That(rows[1][Id]).IsEqualTo(BlockRows + 1);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
