// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks fixed-width packed shifts against string operations.</summary>
public sealed class BitShiftTests
{
    /// <summary>Spans byte and machine word boundaries.</summary>
    private const int MaximumLength = 130;

    /// <summary>Period of the deterministic input pattern.</summary>
    private const int PatternPeriod = 7;

    /// <summary>Number of set values in each pattern period.</summary>
    private const int PatternThreshold = 3;

    /// <summary>Checks every shift through and beyond each logical length.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShiftsMatchStringReference()
    {
        for (var length = 0; length <= MaximumLength; length++)
        {
            var text = string.Create(length, length, static (characters, size) =>
            {
                for (var index = 0; index < size; index++)
                {
                    characters[index] = ((index * index) + size) % PatternPeriod < PatternThreshold ? '1' : '0';
                }
            });
            var value = BitString.Parse(text);
            for (var count = 0; count <= length + 1; count++)
            {
                foreach (var left in new[] { true, false })
                {
                    var expected = ReferenceShift(text, count, left);
                    var actual = value.Shift(count, left);
                    await Assert.That(actual.ToString()).IsEqualTo(expected);
                    await Assert.That(actual).IsEqualTo(BitString.Parse(expected));
                    await Assert.That(value.ToString()).IsEqualTo(text);
                }
            }
        }
    }

    /// <summary>Checks large counts without narrowing them to an integer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeCountsClearTheValue()
    {
        foreach (var text in new[] { string.Empty, "1", "101010101", "11111111111111111" })
        {
            var value = BitString.Parse(text);
            foreach (var count in new[] { (Int128)int.MaxValue, (Int128)long.MaxValue, Int128.MaxValue })
            {
                foreach (var left in new[] { true, false })
                {
                    await Assert.That(value.Shift(count, left)).IsEqualTo(BitString.Parse(new string('0', text.Length)));
                    await Assert.That(value.ToString()).IsEqualTo(text);
                }
            }
        }
    }

    /// <summary>Rejects negative counts even for an empty value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeCountsAreRejected()
    {
        foreach (var text in new[] { string.Empty, "101010101" })
        {
            var value = BitString.Parse(text);
            foreach (var count in new[] { (Int128)(-1), Int128.MinValue })
            {
                foreach (var left in new[] { true, false })
                {
                    await Assert.That(() => value.Shift(count, left)).Throws<FormatException>();
                    await Assert.That(value.ToString()).IsEqualTo(text);
                }
            }
        }
    }

    /// <summary>Constructs the shifted digits independently of packed storage.</summary>
    /// <param name="text">Original digits.</param>
    /// <param name="count">Nonnegative shift count.</param>
    /// <param name="left">Whether to shift toward the left.</param>
    /// <returns>The fixed-width shifted digits.</returns>
    private static string ReferenceShift(string text, int count, bool left)
    {
        var amount = Math.Min(text.Length, count);
        var zeros = new string('0', amount);
        return left ? text[amount..] + zeros : zeros + text[..(text.Length - amount)];
    }
}
