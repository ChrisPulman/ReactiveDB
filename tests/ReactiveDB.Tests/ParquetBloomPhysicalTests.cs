// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical Bloom blocks, hash vectors and byte ownership.</summary>
public sealed class ParquetBloomPhysicalTests
{
    /// <summary>Bytes in one split block.</summary>
    private const int BlockSize = 32;

    /// <summary>Bytes in two split blocks.</summary>
    private const int TwoBlocks = 64;

    /// <summary>Bytes in three split blocks.</summary>
    private const int ThreeBlocks = 96;

    /// <summary>Bytes in four split blocks.</summary>
    private const int FourBlocks = 128;

    /// <summary>Bytes in a larger filter.</summary>
    private const int LargeFilter = 1024;

    /// <summary>Number of split-block words.</summary>
    private const int Lanes = 8;

    /// <summary>Seed-zero hash of an empty byte sequence.</summary>
    private const ulong EmptyHash = 0xef46db3751d8e999UL;

    /// <summary>Seed-zero hash of ASCII abc.</summary>
    private const ulong TextHash = 0x44bc2cf5ad770999UL;

    /// <summary>Independently specified empty-value split block.</summary>
    private const string EmptyBlock = "0000002001000000000000020000001000400000000040000000002000000040";

    /// <summary>Independently specified abc split block.</summary>
    private const string TextBlock = "0020000000080000000080000000200040000000004000000000002000000020";

    /// <summary>A fresh zero-filled split block.</summary>
    private const string ZeroBlock = "0000000000000000000000000000000000000000000000000000000000000000";

    /// <summary>Checks hash and physical bit placement against independently specified vectors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KnownHashAndBlockVectors()
    {
        await Assert.That(ParquetBloomFilter.Hash(ReadOnlySpan<byte>.Empty)).IsEqualTo(EmptyHash);
        await Assert.That(ParquetBloomFilter.Hash("abc"u8)).IsEqualTo(TextHash);
        var empty = new ParquetBloomFilter(BlockSize);
        empty.AddPhysical(ReadOnlySpan<byte>.Empty);
        await Assert.That(Convert.ToHexString(empty.Blocks.Span)).IsEqualTo(EmptyBlock);
        var text = new ParquetBloomFilter(BlockSize);
        text.AddPhysical("abc"u8);
        await Assert.That(Convert.ToHexString(text.Blocks.Span)).IsEqualTo(TextBlock);
    }

    /// <summary>Maps the high hash half proportionally to block offsets.</summary>
    /// <param name="hash">Hash value.</param>
    /// <param name="byteCount">Serialized filter length.</param>
    /// <param name="expected">Expected byte offset.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0UL, BlockSize, 0)]
    [Arguments(ulong.MaxValue, BlockSize, 0)]
    [Arguments(0x8000000000000000UL, TwoBlocks, BlockSize)]
    [Arguments(0x4000000000000000UL, ThreeBlocks, 0)]
    [Arguments(0x8000000000000000UL, ThreeBlocks, BlockSize)]
    [Arguments(0xc000000000000000UL, ThreeBlocks, TwoBlocks)]
    [Arguments(0x4000000000000000UL, FourBlocks, BlockSize)]
    [Arguments(0x8000000000000000UL, FourBlocks, TwoBlocks)]
    [Arguments(0xc000000000000000UL, FourBlocks, ThreeBlocks)]
    [Arguments(ulong.MaxValue, FourBlocks, ThreeBlocks)]
    public async Task BlockOffsets(ulong hash, int byteCount, int expected) =>
        await Assert.That(ParquetBloomFilter.BlockOffset(hash, byteCount)).IsEqualTo(expected);

    /// <summary>Every split-block lane must contain its corresponding hash bit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresEveryLane()
    {
        var original = Convert.FromHexString(EmptyBlock);
        await Assert.That(ParquetBloomFilter.BlockContains(original, EmptyHash)).IsTrue();
        await Assert.That(ParquetBloomFilter.BlockContains(original, TextHash)).IsFalse();
        for (var lane = 0; lane < Lanes; lane++)
        {
            var missing = (byte[])original.Clone();
            Array.Clear(missing, lane * sizeof(uint), sizeof(uint));
            await Assert.That(ParquetBloomFilter.BlockContains(missing, EmptyHash)).IsFalse();
        }
    }

    /// <summary>Physical insertions are found in the selected block at several filter sizes.</summary>
    /// <param name="byteCount">Serialized filter size.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(BlockSize)]
    [Arguments(TwoBlocks)]
    [Arguments(ThreeBlocks)]
    [Arguments(FourBlocks)]
    [Arguments(LargeFilter)]
    public async Task PhysicalInsertionsSelectBlocks(int byteCount)
    {
        var filter = new ParquetBloomFilter(byteCount);
        filter.AddPhysical(ReadOnlySpan<byte>.Empty);
        filter.AddPhysical("abc"u8);
        var emptyOffset = ParquetBloomFilter.BlockOffset(EmptyHash, byteCount);
        var textOffset = ParquetBloomFilter.BlockOffset(TextHash, byteCount);
        await Assert.That(ParquetBloomFilter.BlockContains(filter.Blocks.Slice(emptyOffset, BlockSize).Span, EmptyHash)).IsTrue();
        await Assert.That(ParquetBloomFilter.BlockContains(filter.Blocks.Slice(textOffset, BlockSize).Span, TextHash)).IsTrue();
        await Assert.That(filter.MightContain([])).IsTrue();
        await Assert.That(filter.MightContain("abc"u8.ToArray())).IsTrue();
    }

    /// <summary>The internal view aliases live blocks while public import and export copy bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ViewAndCopies()
    {
        var filter = new ParquetBloomFilter(BlockSize);
        var view = filter.Blocks;
        var before = filter.ToBytes();
        filter.AddPhysical("abc"u8);
        await Assert.That(Convert.ToHexString(view.Span)).IsEqualTo(TextBlock);
        await Assert.That(Convert.ToHexString(before)).IsEqualTo(ZeroBlock);

        var exported = filter.ToBytes();
        var imported = ParquetBloomFilter.FromBytes(exported);
        Array.Clear(exported);
        await Assert.That(Convert.ToHexString(filter.Blocks.Span)).IsEqualTo(TextBlock);
        await Assert.That(Convert.ToHexString(imported.Blocks.Span)).IsEqualTo(TextBlock);
        filter.AddPhysical(ReadOnlySpan<byte>.Empty);
        await Assert.That(Convert.ToHexString(imported.Blocks.Span)).IsEqualTo(TextBlock);
    }
}
