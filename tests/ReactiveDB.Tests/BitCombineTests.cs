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
        const int maximumLength = 145;
        const int sampleCount = 4;
        const int seed = 980;
        var random = new Random(seed);
        foreach (var operation in new[] { "&", "|", "XOR" })
        {
            for (var length = 0; length <= maximumLength; length++)
            {
                for (var sample = 0; sample < sampleCount; sample++)
                {
                    var leftDigits = new char[length];
                    var rightDigits = new char[length];
                    var expectedDigits = new char[length];
                    for (var index = 0; index < length; index++)
                    {
                        var leftBit = random.Next(2) != 0;
                        var rightBit = random.Next(2) != 0;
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
                    await Assert.That(actual).IsEqualTo(BitString.Parse(new string(expectedDigits)));
                    await Assert.That(actual.Length).IsEqualTo(length);
                    await Assert.That(left.ToString()).IsEqualTo(leftText);
                    await Assert.That(right.ToString()).IsEqualTo(rightText);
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
            foreach (var (left, right) in new[] { ("", "1"), ("1", "11"), ("11111111", "111111111") })
            {
                var first = BitString.Parse(left);
                var second = BitString.Parse(right);
                await Assert.That(() => BitString.Combine(first, second, operation)).Throws<FormatException>();
                await Assert.That(() => BitString.Combine(second, first, operation)).Throws<FormatException>();
            }
        }
    }
}
