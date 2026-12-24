// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compacted set-operation output around validity-word and batch boundaries.</summary>
public sealed class IntegerSetMaskTests
{
    /// <summary>Distance from each boundary to the outer probe.</summary>
    private const int ProbeDistance = 2;

    /// <summary>Preserves nulls across validity words and the maximum output batch size.</summary>
    /// <param name="length">Number of input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(63)]
    [Arguments(64)]
    [Arguments(65)]
    [Arguments(2047)]
    [Arguments(2048)]
    [Arguments(2049)]
    public async Task UnionAllPreservesValidityAtBoundaries(int length)
    {
        var expected = Values(length);
        IntegerBatch[] left = [default, IntegerSetData.Batch(expected), default];
        IntegerBatch[] right = [default];
        var output = await Collect(left.ToAsyncEnumerable().SetBatchesAsync(right.ToAsyncEnumerable(), IntegerSetOperation.UnionAll, CancellationToken.None));

        await Assert.That(output.Count > 0).IsTrue();
        await CheckShape(output);
        var actual = await IntegerSetData.Read(output.ToAsyncEnumerable());
        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Reindexes selected rows and validity bits after removing preceding rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExceptAllCompactsSelectedRowsAndValidity()
    {
        const int Removed = 5;
        const int Length = 2052;
        var expected = Values(Length);
        var logical = new int?[Removed + expected.Length];
        for (var index = 0; index < Removed; index++)
        {
            logical[index] = -1;
        }

        Array.Copy(expected, 0, logical, Removed, expected.Length);
        var physical = new int?[logical.Length];
        var selection = new int[logical.Length];
        for (var index = 0; index < logical.Length; index++)
        {
            selection[index] = logical.Length - index - 1;
            physical[selection[index]] = logical[index];
        }

        var input = IntegerSetData.Batch(physical);
        IntegerBatch[] left = [new(input.Values, input.Validity, selection)];
        IntegerBatch[] right = [IntegerSetData.Batch(-1, -1, -1, -1, -1)];
        var output = await Collect(left.ToAsyncEnumerable().SetBatchesAsync(right.ToAsyncEnumerable(), IntegerSetOperation.ExceptAll, CancellationToken.None));

        await Assert.That(output.Count > 1).IsTrue();
        await CheckShape(output);
        var actual = await IntegerSetData.Read(output.ToAsyncEnumerable());
        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Does not emit empty batches when every row is removed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExceptAllDoesNotEmitEmptyBatches()
    {
        IntegerBatch[] left = [default, IntegerSetData.Batch(1, null, 1), default];
        IntegerBatch[] right = [IntegerSetData.Batch(1, null, 1)];
        var output = await Collect(left.ToAsyncEnumerable().SetBatchesAsync(right.ToAsyncEnumerable(), IntegerSetOperation.ExceptAll, CancellationToken.None));

        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Creates values with alternating validity around significant boundaries.</summary>
    /// <param name="length">Number of values.</param>
    /// <returns>Nullable values.</returns>
    private static int?[] Values(int length)
    {
        const int WordBoundary = 64;
        const int BatchBoundary = 2048;
        var values = new int?[length];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = index;
        }

        int[] probes =
        [
            0,
            WordBoundary - ProbeDistance,
            WordBoundary - 1,
            WordBoundary + 1,
            WordBoundary + ProbeDistance,
            BatchBoundary - ProbeDistance,
            BatchBoundary - 1,
            BatchBoundary + 1,
            BatchBoundary + ProbeDistance,
        ];
        foreach (var index in probes)
        {
            if (index < length)
            {
                values[index] = null;
            }
        }

        return values;
    }

    /// <summary>Collects batches for independent shape and value checks.</summary>
    /// <param name="batches">Output stream.</param>
    /// <returns>Collected batches.</returns>
    private static async Task<List<IntegerBatch>> Collect(IAsyncEnumerable<IntegerBatch> batches)
    {
        var output = new List<IntegerBatch>();
        await foreach (var batch in batches)
        {
            output.Add(batch);
        }

        return output;
    }

    /// <summary>Checks output batches are compact, nonempty and bounded.</summary>
    /// <param name="batches">Output batches.</param>
    /// <returns>Check completion.</returns>
    private static async Task CheckShape(IEnumerable<IntegerBatch> batches)
    {
        const int MaximumBatchSize = 2048;
        foreach (var batch in batches)
        {
            await Assert.That(batch.Selection.HasValue).IsFalse();
            await Assert.That(batch.Count > 0).IsTrue();
            await Assert.That(batch.Count <= MaximumBatchSize).IsTrue();
            await Assert.That(batch.Values.Length).IsEqualTo(batch.Count);
        }
    }
}
