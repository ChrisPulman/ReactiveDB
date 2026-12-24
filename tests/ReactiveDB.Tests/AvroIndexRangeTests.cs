// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed Avro record range reads.</summary>
public sealed class AvroIndexRangeTests
{
    /// <summary>First record in the second block.</summary>
    private const int SecondBlockFirst = 2;

    /// <summary>Index of the block following the selected range.</summary>
    private const int FollowingBlock = 2;

    /// <summary>Reads every valid slice of the five-record fixture in order.</summary>
    /// <param name="first">Zero-based first record.</param>
    /// <param name="count">Number of records to read.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(0, 1)]
    [Arguments(0, 2)]
    [Arguments(0, 3)]
    [Arguments(0, 4)]
    [Arguments(0, 5)]
    [Arguments(1, 0)]
    [Arguments(1, 1)]
    [Arguments(1, 2)]
    [Arguments(1, 3)]
    [Arguments(1, 4)]
    [Arguments(2, 0)]
    [Arguments(2, 1)]
    [Arguments(2, 2)]
    [Arguments(2, 3)]
    [Arguments(3, 0)]
    [Arguments(3, 1)]
    [Arguments(3, 2)]
    [Arguments(4, 0)]
    [Arguments(4, 1)]
    [Arguments(5, 0)]
    public async Task ValidSlicesReadInOrder(int first, int count)
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source);
        var rows = await AvroFile.ReadRangeAsync(source, index, first, count).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        for (var ordinal = 0; ordinal < rows.Length; ordinal++)
        {
            await Assert.That(rows[ordinal]["id"]).IsEqualTo(first + ordinal);
        }

        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Empty Avro containers permit an empty range at the origin.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyFileHasEmptyRange()
    {
        await using var source = await AvroIndexFixture.OpenAsync(count: 0);
        var index = await AvroFile.ReadIndexAsync(source);
        var rows = await AvroFile.ReadRangeAsync(source, index, 0, 0).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Crosses block boundaries with every supported codec.</summary>
    /// <param name="codec">The container codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task CrossBlockRangeReadsCompressedRecords(AvroCodec codec)
    {
        const int first = 1;
        const int count = 3;
        await using var source = await AvroIndexFixture.OpenAsync(codec);
        var index = await AvroFile.ReadIndexAsync(source);
        var rows = await AvroFile.ReadRangeAsync(source, index, first, count).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        for (var ordinal = 0; ordinal < rows.Length; ordinal++)
        {
            await Assert.That(rows[ordinal]["id"]).IsEqualTo(first + ordinal);
        }
    }

    /// <summary>A range ending inside a block does not read a later block.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RangeStopsBeforeFollowingBlock()
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source);
        var rows = await AvroFile.ReadRangeAsync(source, index, SecondBlockFirst, 1).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(SecondBlockFirst);
        await Assert.That(source.Position).IsEqualTo(index.Blocks[FollowingBlock].Offset);
    }
}
