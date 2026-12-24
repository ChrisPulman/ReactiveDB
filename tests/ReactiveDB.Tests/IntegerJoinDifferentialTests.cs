// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares bounded integer joins with an independent nested-loop oracle.</summary>
public sealed class IntegerJoinDifferentialTests
{
    /// <summary>Checks deterministic nullable, duplicate and selected inputs across batch boundaries.</summary>
    /// <param name="kind">Join semantics under test.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerJoinKind.Inner)]
    [Arguments(IntegerJoinKind.Left)]
    [Arguments(IntegerJoinKind.Right)]
    [Arguments(IntegerJoinKind.Full)]
    [Arguments(IntegerJoinKind.Semi)]
    [Arguments(IntegerJoinKind.Anti)]
    public async Task MatchesNestedLoops(IntegerJoinKind kind)
    {
        const int Seed = 10_300;
        const int MaximumLength = 13;
        const int CaseCount = MaximumLength * MaximumLength;
        int[] sizes = [1, 2, 7, 32];
        for (var scenario = 0; scenario < CaseCount; scenario++)
        {
            var left = CreateBatches(Seed + scenario, scenario % MaximumLength);
            var right = CreateBatches(Seed - scenario, (scenario / MaximumLength) % MaximumLength);
            var expected = NestedLoops(kind, Flatten(left), Flatten(right));
            foreach (var size in sizes)
            {
                var actual = await IntegerJoinFixture.Collect(kind, size, left, right);
                await Assert.That(actual.Length).IsEqualTo(expected.Count);
                for (var index = 0; index < expected.Count; index++)
                {
                    await Assert.That(actual[index]).IsEqualTo(expected[index]);
                }
            }
        }
    }

    /// <summary>Builds several batches with reproducible duplicate keys and nullable selections.</summary>
    /// <param name="seed">Deterministic scenario offset.</param>
    /// <param name="length">Physical length of each batch.</param>
    /// <returns>Batches with empty boundary batches.</returns>
    private static IntegerBatch[] CreateBatches(int seed, int length)
    {
        const int BatchCount = 3;
        const int KeyCount = 5;
        const int NullFrequency = 3;
        const int BitsPerWord = 64;
        const int BoundaryBatches = 2;
        const int KeyMidpoint = 2;
        const int SelectionFrequency = 2;
        const int KeyStride = 7;
        const int SelectionStride = 3;
        var batches = new IntegerBatch[BatchCount + BoundaryBatches];
        for (var batchIndex = 1; batchIndex <= BatchCount; batchIndex++)
        {
            var values = new int[length];
            var validity = new ulong[(length + BitsPerWord - 1) / BitsPerWord];
            var selection = new int[length];
            for (var index = 0; index < length; index++)
            {
                values[index] = ((seed + (index * KeyStride) + batchIndex) % KeyCount) - KeyMidpoint;
                if ((seed + index + batchIndex) % NullFrequency != 0)
                {
                    validity[index / BitsPerWord] |= 1UL << (index % BitsPerWord);
                }

                selection[index] = (seed + (index * SelectionStride) + batchIndex) % length;
            }

            batches[batchIndex] = new(values, validity, batchIndex % SelectionFrequency == 0 ? selection : (ReadOnlyMemory<int>?)null);
        }

        return batches;
    }

    /// <summary>Reads logical nullable lanes without using production join helpers.</summary>
    /// <param name="batches">Input batches in enumeration order.</param>
    /// <returns>Nullable keys in logical row order.</returns>
    private static List<int?> Flatten(IntegerBatch[] batches)
    {
        const int BitsPerWord = 64;
        var lanes = new List<int?>();
        foreach (var batch in batches)
        {
            for (var lane = 0; lane < batch.Count; lane++)
            {
                var physical = batch.Selection is { } selected ? selected.Span[lane] : lane;
                var valid = batch.Validity is not { } mask || (mask.Span[physical / BitsPerWord] & (1UL << (physical % BitsPerWord))) != 0;
                lanes.Add(valid ? batch.Values.Span[physical] : null);
            }
        }

        return lanes;
    }

    /// <summary>Computes stable row pairs using only scalar equality and nested loops.</summary>
    /// <param name="kind">Join semantics.</param>
    /// <param name="left">Logical left keys.</param>
    /// <param name="right">Logical right keys.</param>
    /// <returns>Expected row pairs in stable order.</returns>
    private static List<IntegerJoinMatch> NestedLoops(IntegerJoinKind kind, List<int?> left, List<int?> right)
    {
        var result = new List<IntegerJoinMatch>();
        var matchedRight = new bool[right.Count];
        for (var leftRow = 0; leftRow < left.Count; leftRow++)
        {
            var matched = false;
            for (var rightRow = 0; rightRow < right.Count; rightRow++)
            {
                if (left[leftRow] is not { } key || right[rightRow] is not { } other || key != other)
                {
                    continue;
                }

                matched = true;
                matchedRight[rightRow] = true;
                if (kind is not (IntegerJoinKind.Semi or IntegerJoinKind.Anti))
                {
                    result.Add(new(leftRow, rightRow));
                }
            }

            AddLeftResult(result, kind, leftRow, matched);
        }

        if (kind is IntegerJoinKind.Right or IntegerJoinKind.Full)
        {
            AddUnmatchedRight(result, matchedRight);
        }

        return result;
    }

    /// <summary>Adds the single left row required by existence or outer join semantics.</summary>
    /// <param name="result">Expected row pairs.</param>
    /// <param name="kind">Join semantics.</param>
    /// <param name="row">Logical left row.</param>
    /// <param name="matched">Whether any right key matched.</param>
    private static void AddLeftResult(List<IntegerJoinMatch> result, IntegerJoinKind kind, int row, bool matched)
    {
        if ((matched && kind == IntegerJoinKind.Semi)
            || (!matched && kind is IntegerJoinKind.Anti or IntegerJoinKind.Left or IntegerJoinKind.Full))
        {
            result.Add(new(row, null));
        }
    }

    /// <summary>Appends unmatched right rows in their original order.</summary>
    /// <param name="result">Expected row pairs.</param>
    /// <param name="matchedRight">Matched state for each right row.</param>
    private static void AddUnmatchedRight(List<IntegerJoinMatch> result, bool[] matchedRight)
    {
        for (var rightRow = 0; rightRow < matchedRight.Length; rightRow++)
        {
            if (!matchedRight[rightRow])
            {
                result.Add(new(null, rightRow));
            }
        }
    }
}
