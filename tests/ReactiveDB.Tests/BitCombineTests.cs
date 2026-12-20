// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests binary operations on packed bit strings.</summary>
public sealed class BitCombineTests
{
    /// <summary>Verifies each operation against a per-character reference across byte and word boundaries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Combine_MatchesCharacterReference()
    {
        const int maximumLength = 545;
        const int sampleCount = 4;
        foreach (var operation in new[] { "&", "|", "XOR" })
        {
            for (var length = 0; length <= maximumLength; length++)
            {
                for (var sample = 0; sample < sampleCount; sample++)
                {
                    await CheckAsync(operation, length, sample);
                }
            }
        }
    }

    /// <summary>Rejects unequal logical lengths even when their packed byte counts match.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Combine_DifferentLengths_ThrowsFormatException()
    {
        foreach (var operation in new[] { "&", "|", "XOR" })
        {
            foreach (var (left, right) in new[] { (string.Empty, "1"), ("1", "11"), ("11111111", "111111111") })
            {
                var first = BitString.Parse(left);
                var second = BitString.Parse(right);
                await Assert.That(() => BitString.Combine(first, second, operation)).Throws<FormatException>();
                await Assert.That(() => BitString.Combine(second, first, operation)).Throws<FormatException>();
            }
        }
    }

    /// <summary>Checks one deterministic pair against a digit-by-digit oracle.</summary>
    /// <param name="operation">Logical operation.</param>
    /// <param name="length">Number of bits.</param>
    /// <param name="sample">Pattern offset.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(string operation, int length, int sample)
    {
        const int period = 7;
        const int threshold = 3;
        var leftDigits = new char[length];
        var rightDigits = new char[length];
        var expectedDigits = new char[length];
        for (var index = 0; index < length; index++)
        {
            var leftBit = ((index + sample) & 1) != 0;
            var rightBit = (((index * index) + sample) % period) < threshold;
            leftDigits[index] = leftBit ? '1' : '0';
            rightDigits[index] = rightBit ? '1' : '0';
            var expectedBit = operation switch
            {
                "&" => leftBit && rightBit,
                "|" => leftBit || rightBit,
                _ => leftBit != rightBit,
            };
            expectedDigits[index] = expectedBit ? '1' : '0';
        }

        var leftText = new string(leftDigits);
        var rightText = new string(rightDigits);
        var left = BitString.Parse(leftText);
        var right = BitString.Parse(rightText);
        var actual = BitString.Combine(left, right, operation);
        await Assert.That(actual).IsEqualTo(BitString.Parse(new(expectedDigits)));
        await Assert.That(actual.Length).IsEqualTo(length);
        await Assert.That(left.ToString()).IsEqualTo(leftText);
        await Assert.That(right.ToString()).IsEqualTo(rightText);
    }
}
