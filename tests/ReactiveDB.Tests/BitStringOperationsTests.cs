// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks packed operations against ordinary binary strings.</summary>
public sealed class BitStringOperationsTests
{
    /// <summary>Maximum sequence length, spanning byte and machine word boundaries.</summary>
    private const int MaximumLength = 150;

    /// <summary>Pattern period.</summary>
    private const int PatternPeriod = 7;

    /// <summary>Pattern threshold.</summary>
    private const int PatternThreshold = 3;

    /// <summary>Checks population counts, replacement, padding and ordinal search.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OperationsMatchStrings()
    {
        for (var length = 0; length <= MaximumLength; length++)
        {
            var text = string.Create(length, length, static (characters, size) =>
            {
                for (var position = 0; position < size; position++)
                {
                    characters[position] = ((position * position) + size) % PatternPeriod < PatternThreshold ? '1' : '0';
                }
            });
            var bits = BitString.Parse(text);
            await Assert.That(bits.CountOnes()).IsEqualTo(CountOnes(text));
            await CheckReplacements(bits, text);

            for (var targetLength = length; targetLength <= MaximumLength; targetLength++)
            {
                await Assert.That(bits.PadLeft(targetLength).ToString()).IsEqualTo(text.PadLeft(targetLength, '0'));
            }

            foreach (var needle in new[] { string.Empty, "0", "1", "00", "11", "101", "0101", text, $"{text}1" })
            {
                await Assert.That(bits.IndexOf(BitString.Parse(needle))).IsEqualTo(text.IndexOf(needle, StringComparison.Ordinal));
            }

            for (var start = 0; start < length; start++)
            {
                var needle = text[start..];
                await Assert.That(bits.IndexOf(BitString.Parse(needle))).IsEqualTo(text.IndexOf(needle, StringComparison.Ordinal));
            }
        }
    }

    /// <summary>Checks overlapping candidates and missing suffixes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OverlappingSearchMatchesOrdinalSearch()
    {
        foreach (var text in new[] { "000000000000000000000000000000001", "111110", "1010101011", "000000001", "11111111111111110" })
        {
            foreach (var needle in new[] { "000000000000001", "000000000000010", "11110", "10101", "0101011", "00001", "111111110", "0000000000" })
            {
                await Assert.That(BitString.Parse(text).IndexOf(BitString.Parse(needle))).IsEqualTo(text.IndexOf(needle, StringComparison.Ordinal));
            }
        }
    }

    /// <summary>Checks invalid indexes, undersized padding and null search values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidArgumentsAreRejected()
    {
        var bits = BitString.Parse("101010101");
        await Assert.That(() => bits.SetBit(-1, true)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => bits.SetBit(bits.Length, false)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => BitString.Parse(string.Empty).SetBit(0, true)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => bits.PadLeft(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => bits.PadLeft(bits.Length - 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => bits.IndexOf(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Counts reference digits with explicit iteration.</summary>
    /// <param name="text">Binary digits.</param>
    /// <returns>Number of set digits.</returns>
    private static int CountOnes(string text)
    {
        var count = 0;
        foreach (var character in text)
        {
            if (character == '1')
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Checks immutable replacements against reference strings.</summary>
    /// <param name="bits">Packed value.</param>
    /// <param name="text">Reference digits.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckReplacements(BitString bits, string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            foreach (var replacement in new[] { false, true })
            {
                var expected = string.Create(text.Length, (text, index, replacement), static (characters, state) =>
                {
                    state.text.AsSpan().CopyTo(characters);
                    characters[state.index] = state.replacement ? '1' : '0';
                });
                await Assert.That(bits.SetBit(index, replacement).ToString()).IsEqualTo(expected);
                await Assert.That(bits.ToString()).IsEqualTo(text);
            }
        }
    }
}
