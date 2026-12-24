// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks empty and null inputs for integer set operations.</summary>
public sealed class IntegerSetEmptyTests
{
    /// <summary>Second distinct value used in the inputs.</summary>
    private const int Two = 2;

    /// <summary>Third distinct value used in the inputs.</summary>
    private const int Three = 3;

    /// <summary>Checks each operation with an empty left, right and both operands.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyOperands()
    {
        IntegerBatch[] empty = [];
        IntegerBatch[] rows = [IntegerSetData.Batch(Two, Two, null)];
        foreach (var operation in Enum.GetValues<IntegerSetOperation>())
        {
            int?[] leftExpected = operation switch
            {
                IntegerSetOperation.Union or IntegerSetOperation.Except => [Two, null],
                IntegerSetOperation.UnionAll or IntegerSetOperation.ExceptAll => [Two, Two, null],
                _ => [],
            };
            int?[] rightExpected = operation switch
            {
                IntegerSetOperation.Union => [Two, null],
                IntegerSetOperation.UnionAll => [Two, Two, null],
                _ => [],
            };

            await AssertRows(await IntegerSetData.Apply(operation, rows, empty), leftExpected);
            await AssertRows(await IntegerSetData.Apply(operation, empty, rows), rightExpected);
            await AssertRows(await IntegerSetData.Apply(operation, empty, empty), []);
        }
    }

    /// <summary>Checks default empty batches between data batches on both operands.</summary>
    /// <returns>The test task.</returns>
    /// <exception cref="InvalidOperationException">An unexpected operation was supplied.</exception>
    [Test]
    public async Task InterleavedDefaultBatches()
    {
        IntegerBatch[] left = [default, IntegerSetData.Batch(1, null), default, IntegerSetData.Batch(1, Two), default];
        IntegerBatch[] right = [default, IntegerSetData.Batch(null, 1), default, IntegerSetData.Batch(null, Three), default];
        foreach (var operation in Enum.GetValues<IntegerSetOperation>())
        {
            int?[] expected = operation switch
            {
                IntegerSetOperation.Union => [1, null, Two, Three],
                IntegerSetOperation.UnionAll => [1, null, 1, Two, null, 1, null, Three],
                IntegerSetOperation.Intersect or IntegerSetOperation.IntersectAll => [1, null],
                IntegerSetOperation.Except => [Two],
                IntegerSetOperation.ExceptAll => [1, Two],
                _ => throw new InvalidOperationException(),
            };

            await AssertRows(await IntegerSetData.Apply(operation, left, right), expected);
        }
    }

    /// <summary>Checks null equality and multiplicity when every input lane is null.</summary>
    /// <returns>The test task.</returns>
    /// <exception cref="InvalidOperationException">An unexpected operation was supplied.</exception>
    [Test]
    public async Task EntirelyNullOperands()
    {
        IntegerBatch[] left = [IntegerSetData.Batch(null, null, null)];
        IntegerBatch[] right = [IntegerSetData.Batch(null, null)];
        foreach (var operation in Enum.GetValues<IntegerSetOperation>())
        {
            int?[] expected = operation switch
            {
                IntegerSetOperation.Union or IntegerSetOperation.Intersect or IntegerSetOperation.ExceptAll => [null],
                IntegerSetOperation.UnionAll => [null, null, null, null, null],
                IntegerSetOperation.IntersectAll => [null, null],
                IntegerSetOperation.Except => [],
                _ => throw new InvalidOperationException(),
            };

            await AssertRows(await IntegerSetData.Apply(operation, left, right), expected);
        }
    }

    /// <summary>Compares all rows in their emitted order.</summary>
    /// <param name="actual">Actual rows.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRows(int?[] actual, int?[] expected)
    {
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }
}
