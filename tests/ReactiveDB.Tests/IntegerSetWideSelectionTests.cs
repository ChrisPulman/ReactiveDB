// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks set operations over independently selected integer columns.</summary>
public sealed class IntegerSetWideSelectionTests
{
    /// <summary>Uses each column's logical selections, nulls, and duplicate row counts.</summary>
    /// <param name="operation">The set operation to evaluate.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The operation is not supported.</exception>
    [Test]
    [Arguments(IntegerSetOperation.Union)]
    [Arguments(IntegerSetOperation.UnionAll)]
    [Arguments(IntegerSetOperation.Intersect)]
    [Arguments(IntegerSetOperation.IntersectAll)]
    [Arguments(IntegerSetOperation.Except)]
    [Arguments(IntegerSetOperation.ExceptAll)]
    public async Task IndependentRepeatedSelectionsPreserveLogicalRows(IntegerSetOperation operation)
    {
        const int LeftOnlyA = 7;
        const int LeftOnlyB = 8;
        const int NullPayload = 99;
        const int Unselected = 42;

        // Each column has a different selection; invalid payloads must not equal extrema.
        int[] leftA = [int.MinValue, NullPayload, int.MaxValue, LeftOnlyA, Unselected];
        int[] leftB = [int.MaxValue, NullPayload, int.MinValue, LeftOnlyB, Unselected];
        int[] rightA = [NullPayload, int.MinValue, int.MaxValue, Unselected];
        int[] rightB = [int.MinValue, int.MaxValue, NullPayload, Unselected];
        ulong[] leftValidity = [0b11101];
        ulong[] rightAValidity = [0b1110];
        ulong[] rightBValidity = [0b1011];
        int[] leftASelection = [2, 1, 0, 1, 3, 0];
        int[] leftBSelection = [1, 0, 1, 0, 3, 1];
        int[] rightASelection = [0, 1, 0, 2, 1, 0];
        int[] rightBSelection = [1, 2, 0, 1, 2, 0];
        IntegerSetBatch[] left = [new(new IntegerBatch(leftA, leftValidity, leftASelection), new IntegerBatch(leftB, leftValidity, leftBSelection))];
        IntegerSetBatch[] right = [new(new IntegerBatch(rightA, rightAValidity, rightASelection), new IntegerBatch(rightB, rightBValidity, rightBSelection))];

        (int? A, int? B)[] expected = operation switch
        {
            IntegerSetOperation.Union => [(int.MaxValue, null), (null, int.MaxValue), (int.MinValue, null), (LeftOnlyA, LeftOnlyB), (null, int.MinValue), (int.MaxValue, int.MaxValue)],
            IntegerSetOperation.UnionAll =>
            [
                (int.MaxValue, null),
                (null, int.MaxValue),
                (int.MinValue, null),
                (null, int.MaxValue),
                (LeftOnlyA, LeftOnlyB),
                (int.MinValue, null),
                (null, int.MaxValue),
                (int.MinValue, null),
                (null, int.MinValue),
                (int.MaxValue, int.MaxValue),
                (int.MinValue, null),
                (null, int.MinValue),
            ],
            IntegerSetOperation.Intersect => [(null, int.MaxValue), (int.MinValue, null)],
            IntegerSetOperation.IntersectAll => [(null, int.MaxValue), (int.MinValue, null), (int.MinValue, null)],
            IntegerSetOperation.Except => [(int.MaxValue, null), (LeftOnlyA, LeftOnlyB)],
            IntegerSetOperation.ExceptAll => [(int.MaxValue, null), (null, int.MaxValue), (LeftOnlyA, LeftOnlyB)],
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

        var actual = await IntegerSetWideData.Apply(operation, left, right);
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }
}
