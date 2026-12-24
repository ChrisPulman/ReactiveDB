// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer statistics argument validation and pre-cancellation.</summary>
public sealed class IntegerStatisticsArgumentsTests
{
    /// <summary>Validity must cover physical values even when a selection reads only one lane.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ShortPhysicalMaskIsRejectedBeforeReduction()
    {
        var values = new int[IntegerBatch.BitsPerWord + 1];
        ulong[] mask = [1UL];
        int[] selection = [0];
        await Assert.That(() => new IntegerBatch(values, mask, selection).MeasureIntegers(CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects null asynchronous sources for every overload.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullSourcesAreRejected()
    {
        IAsyncEnumerable<IntegerBatch> batches = null!;
        IAsyncEnumerable<ReadOnlyMemory<int>> memories = null!;
        IAsyncEnumerable<(IntegerBatch X, IntegerBatch Y)> pairs = null!;
        await Assert.That(async () => await batches.MeasureIntegersAsync(CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await memories.MeasureIntegersAsync(CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await pairs.RegressIntegersAsync(CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Honors cancellation even when there are no lanes or batches to process.</summary>
    /// <param name="empty">Whether the input is empty.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PreCancellationAppliesToEveryEntryPoint(bool empty)
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        int[] values = empty ? [] : [1];
        var batch = new IntegerBatch(values, null, null);
        await Assert.That(() => batch.MeasureIntegers(cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => batch.RegressIntegers(batch, cancellation.Token)).Throws<OperationCanceledException>();
        IntegerBatch[] batches = empty ? [] : [batch];
        ReadOnlyMemory<int>[] memories = empty ? [] : [values];
        (IntegerBatch X, IntegerBatch Y)[] pairs = empty ? [] : [(batch, batch)];
        await Assert.That(async () => await batches.ToAsyncEnumerable().MeasureIntegersAsync(cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await memories.ToAsyncEnumerable().MeasureIntegersAsync(cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await pairs.ToAsyncEnumerable().RegressIntegersAsync(cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Compares logical selected counts rather than physical buffer lengths.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MismatchedLogicalCountsAreRejected()
    {
        int[] values = [1, 1];
        int[] selection = [0];
        var full = new IntegerBatch(values, null, null);
        var selected = new IntegerBatch(values, null, selection);
        await Assert.That(() => full.RegressIntegers(selected, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => selected.RegressIntegers(full, CancellationToken.None)).Throws<ArgumentException>();
        (IntegerBatch X, IntegerBatch Y)[] pairs = [(full, selected)];
        await Assert.That(async () => await pairs.ToAsyncEnumerable().RegressIntegersAsync(CancellationToken.None)).Throws<ArgumentException>();
        (IntegerBatch X, IntegerBatch Y)[] reversed = [(selected, full)];
        await Assert.That(async () => await reversed.ToAsyncEnumerable().RegressIntegersAsync(CancellationToken.None)).Throws<ArgumentException>();
    }
}
