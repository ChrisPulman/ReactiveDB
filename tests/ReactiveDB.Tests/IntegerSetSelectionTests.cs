// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks set operations over selected nullable integer batches.</summary>
public sealed class IntegerSetSelectionTests
{
    /// <summary>Uses logical row order and multiplicity from both selection vectors.</summary>
    /// <param name="operation">Set operation to evaluate.</param>
    /// <returns>Test completion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The operation is not supported.</exception>
    [Test]
    [Arguments(IntegerSetOperation.Union)]
    [Arguments(IntegerSetOperation.UnionAll)]
    [Arguments(IntegerSetOperation.Intersect)]
    [Arguments(IntegerSetOperation.IntersectAll)]
    [Arguments(IntegerSetOperation.Except)]
    [Arguments(IntegerSetOperation.ExceptAll)]
    public async Task RepeatedReorderedSelectionsUseLogicalRows(IntegerSetOperation operation)
    {
        const int LeftOnly = 7;
        const int RightOnly = 8;

        // The first physical row is null; the last physical row is not selected.
        int[] leftValues = [101, int.MinValue, LeftOnly, int.MaxValue, 9];
        int[] rightValues = [-99, int.MinValue, int.MaxValue, RightOnly, LeftOnly];
        ulong[] validity = [0b11110];
        int[] leftSelection = [3, 0, 1, 0, 2, 1];
        int[] rightSelection = [2, 0, 0, 1, 3, 3];
        IntegerBatch[] left = [new(leftValues, validity, leftSelection)];
        IntegerBatch[] right = [new(rightValues, validity, rightSelection)];

        int?[] expected = operation switch
        {
            IntegerSetOperation.Union => [int.MaxValue, null, int.MinValue, LeftOnly, RightOnly],
            IntegerSetOperation.UnionAll => [int.MaxValue, null, int.MinValue, null, LeftOnly, int.MinValue, int.MaxValue, null, null, int.MinValue, RightOnly, RightOnly],
            IntegerSetOperation.Intersect => [int.MaxValue, null, int.MinValue],
            IntegerSetOperation.IntersectAll => [int.MaxValue, null, int.MinValue, null],
            IntegerSetOperation.Except => [LeftOnly],
            IntegerSetOperation.ExceptAll => [LeftOnly, int.MinValue],
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

        var actual = await IntegerSetData.Apply(operation, left, right);
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }
}
