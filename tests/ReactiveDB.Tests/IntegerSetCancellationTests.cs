// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation of integer batch set operations.</summary>
public sealed class IntegerSetCancellationTests
{
    /// <summary>Either token prevents a pre-canceled operation from producing rows.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="cancelCall">Whether to cancel the call token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.IntersectAll, false)]
    [Arguments(IntegerSetOperation.IntersectAll, true)]
    [Arguments(IntegerSetOperation.UnionAll, false)]
    [Arguments(IntegerSetOperation.UnionAll, true)]
    public async Task PreCanceled(IntegerSetOperation operation, bool cancelCall)
    {
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await (cancelCall ? call : enumeration).CancelAsync();
        var batches = Source().SetBatchesAsync(Source(), operation, call.Token);
        await Assert.That(async () =>
        {
            await foreach (var batch in batches.WithCancellation(enumeration.Token))
            {
                _ = batch;
            }
        }).Throws<OperationCanceledException>();
    }

    /// <summary>A source that cancels while returning a batch cannot bypass either token.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="cancelLeft">Whether the left source cancels.</param>
    /// <param name="cancelCall">Whether to cancel the call token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.IntersectAll, false, false)]
    [Arguments(IntegerSetOperation.IntersectAll, false, true)]
    [Arguments(IntegerSetOperation.IntersectAll, true, false)]
    [Arguments(IntegerSetOperation.IntersectAll, true, true)]
    [Arguments(IntegerSetOperation.UnionAll, false, false)]
    [Arguments(IntegerSetOperation.UnionAll, false, true)]
    [Arguments(IntegerSetOperation.UnionAll, true, false)]
    [Arguments(IntegerSetOperation.UnionAll, true, true)]
    public async Task UncooperativeSource(IntegerSetOperation operation, bool cancelLeft, bool cancelCall)
    {
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var cancellation = cancelCall ? call : enumeration;
        var left = Source(cancelLeft ? cancellation : null);
        var right = Source(cancelLeft ? null : cancellation);
        var batches = left.SetBatchesAsync(right, operation, call.Token);
        await Assert.That(async () =>
        {
            await foreach (var batch in batches.WithCancellation(enumeration.Token))
            {
                await Assert.That(cancellation.IsCancellationRequested).IsFalse();
                _ = batch;
            }
        }).Throws<OperationCanceledException>();
    }

    /// <summary>Returns a batch even when cancellation has just been requested.</summary>
    /// <param name="cancellation">Optional source to cancel before returning the batch.</param>
    /// <returns>An uncooperative batch source.</returns>
    private static async IAsyncEnumerable<IntegerBatch> Source(CancellationTokenSource? cancellation = null)
    {
        if (cancellation is not null)
        {
            await cancellation.CancelAsync();
        }

        yield return IntegerSetData.Batch(1, null, 1, int.MaxValue);
    }
}
