// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation of multi-column integer batch set operations.</summary>
public sealed class IntegerSetWideCancellationTests
{
    /// <summary>Completes a wide operation with independent live call and enumeration tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LinkedTokensComplete()
    {
        const int firstValue = 11;
        const int secondValue = 22;
        const int expectedCount = 1;
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var batches = new[] { IntegerSetWideData.Pair((firstValue, secondValue)) }.ToAsyncEnumerable();
        var count = 0;

        await foreach (var batch in batches.SetBatchesAsync(batches, IntegerSetOperation.IntersectAll, call.Token).WithCancellation(enumeration.Token))
        {
            count += batch.Count;
        }

        await Assert.That(count).IsEqualTo(expectedCount);
        await Assert.That(call.IsCancellationRequested).IsFalse();
        await Assert.That(enumeration.IsCancellationRequested).IsFalse();
    }

    /// <summary>A source returning a batch after cancellation cannot bypass either linked token.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="cancelLeft">Whether the left source cancels.</param>
    /// <param name="cancelCall">Whether to cancel the call token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.Union, false, false)]
    [Arguments(IntegerSetOperation.Union, false, true)]
    [Arguments(IntegerSetOperation.Union, true, false)]
    [Arguments(IntegerSetOperation.Union, true, true)]
    [Arguments(IntegerSetOperation.UnionAll, false, false)]
    [Arguments(IntegerSetOperation.UnionAll, false, true)]
    [Arguments(IntegerSetOperation.UnionAll, true, false)]
    [Arguments(IntegerSetOperation.UnionAll, true, true)]
    [Arguments(IntegerSetOperation.Intersect, false, false)]
    [Arguments(IntegerSetOperation.Intersect, false, true)]
    [Arguments(IntegerSetOperation.Intersect, true, false)]
    [Arguments(IntegerSetOperation.Intersect, true, true)]
    [Arguments(IntegerSetOperation.IntersectAll, false, false)]
    [Arguments(IntegerSetOperation.IntersectAll, false, true)]
    [Arguments(IntegerSetOperation.IntersectAll, true, false)]
    [Arguments(IntegerSetOperation.IntersectAll, true, true)]
    [Arguments(IntegerSetOperation.Except, false, false)]
    [Arguments(IntegerSetOperation.Except, false, true)]
    [Arguments(IntegerSetOperation.Except, true, false)]
    [Arguments(IntegerSetOperation.Except, true, true)]
    [Arguments(IntegerSetOperation.ExceptAll, false, false)]
    [Arguments(IntegerSetOperation.ExceptAll, false, true)]
    [Arguments(IntegerSetOperation.ExceptAll, true, false)]
    [Arguments(IntegerSetOperation.ExceptAll, true, true)]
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

    /// <summary>Returns a wide batch even when cancellation has just been requested.</summary>
    /// <param name="cancellation">Optional source to cancel before returning the batch.</param>
    /// <returns>An uncooperative batch source.</returns>
    private static async IAsyncEnumerable<IntegerSetBatch> Source(CancellationTokenSource? cancellation = null)
    {
        const int firstValue = 11;
        const int secondValue = 22;
        if (cancellation is not null)
        {
            await cancellation.CancelAsync();
        }

        yield return IntegerSetWideData.Pair((firstValue, secondValue), (null, firstValue));
    }
}
