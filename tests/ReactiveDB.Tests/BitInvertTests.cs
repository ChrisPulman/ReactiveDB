// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inversion of immutable packed bit strings.</summary>
public sealed class BitInvertTests
{
    /// <summary>Number of bits in a byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Maximum length, spanning multiple machine words.</summary>
    private const int MaximumLength = 150;

    /// <summary>Period of the mixed reference pattern.</summary>
    private const int PatternPeriod = 7;

    /// <summary>Number of set positions in the mixed pattern period.</summary>
    private const int PatternThreshold = 3;

    /// <summary>Checks every bit against a textual complement, including byte and word boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvertMatchesTextAndPreservesInput()
    {
        for (var length = 0; length <= MaximumLength; length++)
        {
            var mixed = string.Create(length, length, static (characters, size) =>
            {
                for (var index = 0; index < size; index++)
                {
                    characters[index] = ((index * index) + size) % PatternPeriod < PatternThreshold ? '1' : '0';
                }
            });

            foreach (var text in new[] { new string('0', length), new string('1', length), mixed })
            {
                var expected = string.Create(length, text, static (characters, original) =>
                {
                    for (var index = 0; index < original.Length; index++)
                    {
                        characters[index] = original[index] == '0' ? '1' : '0';
                    }
                });
                var input = BitString.Parse(text);
                var originalBytes = input.ToByteArray();
                var inverted = input.Invert();
                var packed = inverted.ToByteArray();

                await Assert.That(inverted.Length).IsEqualTo(length);
                await Assert.That(inverted.ToString()).IsEqualTo(expected);
                await Assert.That(input.ToString()).IsEqualTo(text);
                await Assert.That(input.ToByteArray().SequenceEqual(originalBytes)).IsTrue();
                await Assert.That(inverted.Invert().Equals(input)).IsTrue();

                var remainder = length % BitsPerByte;
                if (remainder != 0)
                {
                    var paddingMask = (1 << (BitsPerByte - remainder)) - 1;
                    await Assert.That(packed[^1] & paddingMask).IsEqualTo(0);
                }
            }
        }
    }
}
