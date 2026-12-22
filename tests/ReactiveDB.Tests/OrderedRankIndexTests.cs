// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered rank range counts against direct enumeration.</summary>
public sealed class OrderedRankIndexTests
{
    /// <summary>Number of rank values in exhaustive input sequences.</summary>
    private const int AlphabetSize = 3;

    /// <summary>Largest exhaustively enumerated sequence length.</summary>
    private const int MaximumSmallLength = 5;

    /// <summary>Permutation step coprime to each tested boundary length.</summary>
    private const int PermutationStep = 7;

    /// <summary>Checks every small sequence, interval, and threshold.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExhaustiveSmallSequences()
    {
        for (var length = 1; length <= MaximumSmallLength; length++)
        {
            var alphabet = Math.Min(AlphabetSize, length);
            var combinations = (int)Math.Pow(alphabet, length);
            for (var code = 0; code < combinations; code++)
            {
                var ranks = new int[length];
                var remaining = code;
                for (var index = 0; index < length; index++)
                {
                    ranks[index] = remaining % alphabet;
                    remaining /= alphabet;
                }

                await CheckAllRanges(ranks, alphabet);
            }
        }
    }

    /// <summary>Checks powers of two and intervals crossing a packed word boundary.</summary>
    /// <param name="length">Input length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(4)]
    [Arguments(8)]
    [Arguments(16)]
    [Arguments(31)]
    [Arguments(32)]
    [Arguments(33)]
    [Arguments(64)]
    [Arguments(65)]
    public async Task PackedBoundaries(int length)
    {
        var ranks = new int[length];
        for (var index = 0; index < length; index++)
        {
            ranks[index] = index * PermutationStep % length;
        }

        await CheckAllRanges(ranks, length);
    }

    /// <summary>Compares every half-open interval with incremental direct counts.</summary>
    /// <param name="ranks">Rank sequence.</param>
    /// <param name="maximumThreshold">Threshold including every rank.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAllRanges(int[] ranks, int maximumThreshold)
    {
        var index = new SqlWindowRanks(ranks, CancellationToken.None);
        for (var threshold = 0; threshold <= maximumThreshold; threshold++)
        {
            for (var lower = 0; lower <= ranks.Length; lower++)
            {
                var expected = 0;
                for (var upper = lower; upper <= ranks.Length; upper++)
                {
                    await Assert.That(index.Less(lower, upper, threshold)).IsEqualTo(expected);
                    if (upper < ranks.Length && ranks[upper] < threshold)
                    {
                        expected++;
                    }
                }
            }
        }
    }
}
