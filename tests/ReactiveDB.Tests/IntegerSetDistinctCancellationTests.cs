// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation while distinct integer batches are enumerated.</summary>
public sealed class IntegerSetDistinctCancellationTests
{
    /// <summary>Row count spanning multiple output blocks.</summary>
    private const int LargeBatchCount = 4_097;

    /// <summary>Column used to identify distinct rows.</summary>
    private const int KeyColumn = 0;

    /// <summary>Key columns passed to wide distinct operations.</summary>
    private static readonly int[] KeyColumns = [KeyColumn];

    /// <summary>Cancellation stops the remaining rows of a partially consumed single-column batch.</summary>
    /// <param name="cancelCall">Whether to cancel the call token instead of the enumeration token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctBatchesAsync_PartiallyConsumedBatch_Cancels(bool cancelCall)
    {
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var source = new[] { LargeBatch() }.ToAsyncEnumerable();
        await using var iterator = source.DistinctBatchesAsync(call.Token).GetAsyncEnumerator(enumeration.Token);

        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(iterator.Current.Count).IsGreaterThan(0);
        await Assert.That(iterator.Current.Count).IsLessThan(LargeBatchCount);
        await (cancelCall ? call : enumeration).CancelAsync();
        await Assert.That(async () => { await iterator.MoveNextAsync(); }).Throws<OperationCanceledException>();
    }

    /// <summary>Cancellation stops the remaining rows of a partially consumed multi-column batch.</summary>
    /// <param name="cancelCall">Whether to cancel the call token instead of the enumeration token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctByBatchesAsync_PartiallyConsumedBatch_Cancels(bool cancelCall)
    {
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var column = LargeBatch();
        var source = new[] { new IntegerSetBatch(column, column) }.ToAsyncEnumerable();
        await using var iterator = source.DistinctByBatchesAsync(KeyColumns, call.Token).GetAsyncEnumerator(enumeration.Token);

        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(iterator.Current.Count).IsGreaterThan(0);
        await Assert.That(iterator.Current.Count).IsLessThan(LargeBatchCount);
        await (cancelCall ? call : enumeration).CancelAsync();
        await Assert.That(async () => { await iterator.MoveNextAsync(); }).Throws<OperationCanceledException>();
    }

    /// <summary>A single-column source cannot emit a batch after requesting cancellation.</summary>
    /// <param name="cancelCall">Whether to cancel the call token instead of the enumeration token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctBatchesAsync_UncooperativeSource_Cancels(bool cancelCall)
    {
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var cancellation = cancelCall ? call : enumeration;
        var batches = UncooperativeSource(LargeBatch(), cancellation).DistinctBatchesAsync(call.Token);

        await Assert.That(async () =>
        {
            await foreach (var batch in batches.WithCancellation(enumeration.Token))
            {
                await Assert.That(cancellation.IsCancellationRequested).IsFalse();
                _ = batch;
            }
        }).Throws<OperationCanceledException>();
    }

    /// <summary>A multi-column source cannot emit a batch after requesting cancellation.</summary>
    /// <param name="cancelCall">Whether to cancel the call token instead of the enumeration token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctByBatchesAsync_UncooperativeSource_Cancels(bool cancelCall)
    {
        using var call = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var cancellation = cancelCall ? call : enumeration;
        var column = LargeBatch();
        var batches = UncooperativeSource(new IntegerSetBatch(column, column), cancellation)
            .DistinctByBatchesAsync(KeyColumns, call.Token);

        await Assert.That(async () =>
        {
            await foreach (var batch in batches.WithCancellation(enumeration.Token))
            {
                await Assert.That(cancellation.IsCancellationRequested).IsFalse();
                _ = batch;
            }
        }).Throws<OperationCanceledException>();
    }

    /// <summary>Creates a batch of distinct values spanning multiple output blocks.</summary>
    /// <returns>The input batch.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IntegerBatch LargeBatch()
    {
        var values = new int[LargeBatchCount];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = index;
        }

        return new(values, null, null);
    }

    /// <summary>Returns a batch even though it has just requested cancellation.</summary>
    /// <typeparam name="T">The batch type.</typeparam>
    /// <param name="batch">The batch to return.</param>
    /// <param name="cancellation">The source to cancel before returning the batch.</param>
    /// <returns>An uncooperative batch source.</returns>
    private static async IAsyncEnumerable<T> UncooperativeSource<T>(T batch, CancellationTokenSource cancellation)
    {
        await cancellation.CancelAsync();
        yield return batch;
    }
}
