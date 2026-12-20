// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks packed operations against ordinary binary strings.</summary>
public sealed class BitStringOperationsTests
{
    /// <summary>Maximum sequence length, spanning byte and machine word boundaries.</summary>
    private const int MaximumLength = 150;

    /// <summary>Checks population counts, replacement, padding and ordinal search.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OperationsMatchStrings()
    {
        for (var length = 0; length <= MaximumLength; length++)
        {
            var text = new string(Enumerable.Range(0, length).Select(index => ((index * index) + length) % 7 < 3 ? '1' : '0').ToArray());
            var bits = BitString.Parse(text);
            await Assert.That(bits.CountOnes()).IsEqualTo(text.Count(character => character == '1'));
            for (var index = 0; index < length; index++)
            {
                foreach (var replacement in new[] { false, true })
                {
                    var expected = text.ToCharArray();
                    expected[index] = replacement ? '1' : '0';
                    await Assert.That(bits.SetBit(index, replacement).ToString()).IsEqualTo(new string(expected));
                    await Assert.That(bits.ToString()).IsEqualTo(text);
                }
            }

            for (var targetLength = length; targetLength <= MaximumLength; targetLength++)
            {
                await Assert.That(bits.PadLeft(targetLength).ToString()).IsEqualTo(text.PadLeft(targetLength, '0'));
            }

            foreach (var needle in new[] { string.Empty, "0", "1", "00", "11", "101", "0101", text, text + "1" })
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
        foreach (var text in new[] { "111110", "1010101011", "000000001", "11111111111111110" })
        {
            foreach (var needle in new[] { "11110", "10101", "0101011", "00001", "111111110", "0000000000" })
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
        await Assert.That(() => BitString.Parse(string.Empty).SetBit(0, true)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => bits.PadLeft(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => bits.PadLeft(bits.Length - 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => bits.IndexOf(null!)).Throws<ArgumentNullException>();
    }
}
