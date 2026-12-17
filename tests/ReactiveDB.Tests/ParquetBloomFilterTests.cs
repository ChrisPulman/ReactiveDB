// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical Bloom membership.</summary>
public sealed class ParquetBloomFilterTests
{
    /// <summary>Test size.</summary>
    private const int TooLarge = 134_217_729;

    /// <summary>Test size.</summary>
    private const int BlockSize = 32;

    /// <summary>Test size.</summary>
    private const int TwoBlocks = 64;

    /// <summary>Test size.</summary>
    private const int LengthCases = 100;

    /// <summary>Test size.</summary>
    private const int InvalidSize = 33;

    /// <summary>Checks all hash input lengths and serialized ownership.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        var emptyValue = new ParquetBloomFilter(BlockSize);
        emptyValue.Add([]);
        await Assert.That(Convert.ToHexString(emptyValue.ToBytes())).IsEqualTo("0000002001000000000000020000001000400000000040000000002000000040");
        var textValue = new ParquetBloomFilter(BlockSize);
        textValue.Add("abc"u8.ToArray());
        await Assert.That(Convert.ToHexString(textValue.ToBytes())).IsEqualTo("0020000000080000000080000000200040000000004000000000002000000020");
        var filter = new ParquetBloomFilter(TwoBlocks);
        for (var length = 0; length < LengthCases; length++)
        {
            var value = new byte[length];
            for (var index = 0; index < length; index++)
            {
                value[index] = (byte)index;
            }

            filter.Add(value);
            await Assert.That(filter.MightContain(value)).IsTrue();
            await Assert.That(ParquetBloomFilter.FromBytes(filter.ToBytes()).MightContain(value)).IsTrue();
        }

        for (var word = 0; word < BlockSize; word += sizeof(uint))
        {
            var blocks = new byte[BlockSize];
            Array.Fill(blocks, byte.MaxValue);
            Array.Clear(blocks, word, sizeof(uint));
            var restored = ParquetBloomFilter.FromBytes(blocks);
            Array.Fill(blocks, byte.MaxValue);
            await Assert.That(restored.MightContain([])).IsFalse();
        }

        var copy = emptyValue.ToBytes();
        Array.Clear(copy);
        await Assert.That(emptyValue.MightContain([])).IsTrue();
        await Assert.That(new ParquetBloomFilter(BlockSize).MightContain([])).IsFalse();
        await Assert.That(static () => new ParquetBloomFilter(0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new ParquetBloomFilter(InvalidSize)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new ParquetBloomFilter(TooLarge)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetBloomFilter.FromBytes(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => filter.Add(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => filter.MightContain(null!)).Throws<ArgumentNullException>();
    }
}
