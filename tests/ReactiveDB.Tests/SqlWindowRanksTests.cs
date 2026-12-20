// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks rank selection against independently sorted frame positions.</summary>
public sealed class SqlWindowRanksTests
{
    /// <summary>Exercises complete and partial packed blocks at nonzero offsets.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CrossesBlockBoundaries()
    {
        const int size = 129;
        const int start = 32;
        const int end = 96;
        const int retained = 64;
        var permutation = new int[size];
        for (var i = 0; i < size; i++)
        {
            permutation[i] = size - i - 1;
        }

        var index = new SqlWindowRanks(permutation, CancellationToken.None);
        await CheckFrame(index, permutation, 1, size, new(start, end, retained));
        await CheckFrame(index, permutation, 0, size - 1, new(0, 0, -1));
    }

    /// <summary>Checks every frame and clipped exclusion for diverse deterministic permutations.</summary>
    /// <returns>The test operation.</returns>
    [Test]
    public async Task SelectionMatchesSortedFrames()
    {
        const int two = 2;
        const int three = 3;
        const int four = 4;
        const int five = 5;
        const int six = 6;
        int[][] permutations = [[0], [0, 1], [1, 0], [three, 0, five, 1, four, two], [six, five, four, three, two, 1, 0], [0, two, four, six, 1, three, five]];
        foreach (var permutation in permutations)
        {
            var ranks = new SqlWindowRanks(permutation, CancellationToken.None);
            for (var lower = 0; lower < permutation.Length; lower++)
            {
                for (var upper = lower + 1; upper <= permutation.Length; upper++)
                {
                    await CheckFrame(ranks, permutation, lower, upper, new(0, 0, -1));
                    await CheckExclusions(ranks, permutation, lower, upper);
                }
            }
        }
    }

    /// <summary>Checks that construction observes an already cancelled token.</summary>
    /// <returns>The test operation.</returns>
    [Test]
    public async Task ConstructionObservesCancellation() =>
        await Assert.That(static () => new SqlWindowRanks([0], new CancellationToken(true))).Throws<OperationCanceledException>();

    /// <summary>Checks all contiguous exclusion intervals and retained peers.</summary>
    /// <param name="ranks">Partition index.</param>
    /// <param name="permutation">Source ranks.</param>
    /// <param name="lower">Frame start.</param>
    /// <param name="upper">Exclusive end.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckExclusions(SqlWindowRanks ranks, int[] permutation, int lower, int upper)
    {
        for (var start = lower; start < upper; start++)
        {
            for (var end = start + 1; end <= upper; end++)
            {
                await CheckFrame(ranks, permutation, lower, upper, new(start, end, -1));
                for (var keep = start; keep < end; keep++)
                {
                    await CheckFrame(ranks, permutation, lower, upper, new(start, end, keep));
                }
            }
        }
    }

    /// <summary>Compares every valid ordinal to an independently filtered and sorted reference.</summary>
    /// <param name="ranks">The selection index.</param>
    /// <param name="permutation">Ranks in physical row order.</param>
    /// <param name="lower">The inclusive frame start.</param>
    /// <param name="upper">The exclusive frame end.</param>
    /// <param name="gap">The clipped exclusion and optional retained row.</param>
    /// <returns>The comparison operation.</returns>
    private static async Task CheckFrame(SqlWindowRanks ranks, int[] permutation, int lower, int upper, SqlFrameGap gap)
    {
        var expected = new List<int>(upper - lower);
        for (var position = lower; position < upper; position++)
        {
            if (position < gap.Start || position >= gap.End || position == gap.Keep)
            {
                expected.Add(permutation[position]);
            }
        }

        expected.Sort();
        for (var ordinal = 1; ordinal <= expected.Count; ordinal++)
        {
            await Assert.That(ranks.Select(lower, upper, gap, ordinal)).IsEqualTo(expected[ordinal - 1]);
        }
    }
}
