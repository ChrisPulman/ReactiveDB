// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks random block reads with every Avro container codec.</summary>
public sealed class AvroIndexBlockTests
{
    /// <summary>Number of records per full block.</summary>
    private const int BlockSize = 2;

    /// <summary>Number of records in the fixture.</summary>
    private const int RecordCount = 5;

    /// <summary>Number of blocks in the fixture.</summary>
    private const int BlockCount = 3;

    /// <summary>Identifier in the last block.</summary>
    private const int LastId = 4;

    /// <summary>Reads blocks in reverse order from arbitrary stream positions without closing the input.</summary>
    /// <param name="codec">Object-container compression codec.</param>
    /// <param name="logical">Whether to use logical block decoding.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroCodec.None, false)]
    [Arguments(AvroCodec.Deflate, false)]
    [Arguments(AvroCodec.Snappy, false)]
    [Arguments(AvroCodec.Zstandard, false)]
    [Arguments(AvroCodec.None, true)]
    [Arguments(AvroCodec.Deflate, true)]
    [Arguments(AvroCodec.Snappy, true)]
    [Arguments(AvroCodec.Zstandard, true)]
    public async Task ReverseBlocksFromArbitraryPositions(AvroCodec codec, bool logical)
    {
        await using var source = await AvroIndexFixture.OpenAsync(codec);
        source.Position = source.Length - 1;
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        await Assert.That(index.Codec).IsEqualTo(codec);
        await Assert.That(index.RecordCount).IsEqualTo((long)RecordCount);
        await Assert.That(index.Blocks.Count).IsEqualTo(BlockCount);
        await Assert.That(source.Position).IsEqualTo(source.Length);
        IReadOnlyDictionary<string, object?>? retained = null;
        for (var block = index.Blocks.Count - 1; block >= 0; block--)
        {
            source.Position = block == 0 ? source.Length - 1 : 1;
            var records = logical
                ? AvroFile.ReadBlockLogicalAsync(source, index, block, CancellationToken.None)
                : AvroFile.ReadBlockAsync(source, index, block, CancellationToken.None);
            var rows = await records.ToArrayAsync();
            var expectedCount = block == BlockCount - 1 ? 1 : BlockSize;
            await Assert.That(index.Blocks[block].FirstRecord).IsEqualTo((long)(block * BlockSize));
            await Assert.That(index.Blocks[block].RecordCount).IsEqualTo(expectedCount);
            await Assert.That(rows.Length).IsEqualTo(expectedCount);
            for (var row = 0; row < rows.Length; row++)
            {
                await Assert.That(rows[row]["id"]).IsEqualTo((block * BlockSize) + row);
            }

            if (block == BlockCount - 1)
            {
                retained = rows[0];
            }
        }

        await Assert.That(retained).IsNotNull();
        await Assert.That(retained!["id"]).IsEqualTo(LastId);
        await Assert.That(source.CanRead).IsTrue();
        source.Position = 0;
        await Assert.That(source.ReadByte()).IsEqualTo((int)'O');
    }
}
