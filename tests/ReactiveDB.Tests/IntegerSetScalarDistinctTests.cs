// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar distinct batches and their logical row order.</summary>
public sealed class IntegerSetScalarDistinctTests
{
    /// <summary>A value repeated across batches.</summary>
    private const int RepeatedValue = 17;

    /// <summary>A value encountered after a duplicate.</summary>
    private const int LaterValue = -10;

    /// <summary>A value present in selected and unselected physical rows.</summary>
    private const int SelectedValue = 99;

    /// <summary>Preserves first occurrence order across batches and independent enumerations.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PreservesOrderAcrossIndependentEnumerations()
    {
        IntegerBatch[] batches =
        [
            IntegerSetData.Batch(RepeatedValue, null, int.MinValue, RepeatedValue),
            default,
            IntegerSetData.Batch(null, int.MaxValue, LaterValue, int.MinValue, int.MaxValue),
        ];
        int?[] expected = [RepeatedValue, null, int.MinValue, int.MaxValue, LaterValue];
        var query = batches.ToAsyncEnumerable().DistinctBatchesAsync(CancellationToken.None);

        var first = await IntegerSetData.Read(query);
        var second = await IntegerSetData.Read(query);

        await Assert.That(first.SequenceEqual(expected)).IsTrue();
        await Assert.That(second.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Uses selected physical indices for both values and validity.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UsesSelectionAndPhysicalValidity()
    {
        var physical = IntegerSetData.Batch(SelectedValue, null, int.MaxValue, LaterValue, null, int.MinValue, SelectedValue);
        int[] selection = [5, 4, 2, 1, 6, 0, 3, 2];
        IntegerBatch[] batches = [new(physical.Values, physical.Validity, selection)];
        int?[] expected = [int.MinValue, null, int.MaxValue, SelectedValue, LaterValue];

        var actual = await IntegerSetData.Read(batches.ToAsyncEnumerable().DistinctBatchesAsync(CancellationToken.None));

        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Collapses null rows across batches to one null row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AllNullRowsProduceOneNull()
    {
        IntegerBatch[] batches = [IntegerSetData.Batch(null, null), default, IntegerSetData.Batch(null, null, null)];
        int?[] expected = [null];

        var actual = await IntegerSetData.Read(batches.ToAsyncEnumerable().DistinctBatchesAsync(CancellationToken.None));

        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Produces no rows for empty input and empty batches.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyInputProducesNoRows()
    {
        IntegerBatch[] empty = [];
        IntegerBatch[] emptyBatches = [default, IntegerSetData.Batch(), default];

        var fromEmpty = await IntegerSetData.Read(empty.ToAsyncEnumerable().DistinctBatchesAsync(CancellationToken.None));
        var fromEmptyBatches = await IntegerSetData.Read(emptyBatches.ToAsyncEnumerable().DistinctBatchesAsync(CancellationToken.None));

        await Assert.That(fromEmpty.Length).IsEqualTo(0);
        await Assert.That(fromEmptyBatches.Length).IsEqualTo(0);
    }
}
