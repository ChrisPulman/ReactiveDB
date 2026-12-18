// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vector reductions against scalar arithmetic.</summary>
public sealed class IntegerBatchReductionTests
{
    /// <summary>Checks vector widths, tails, empty batches and extreme integers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Differential()
    {
        for (var length = 0; length < System.Numerics.Vector<int>.Count * byte.MaxValue; length++)
        {
            var values = new int[length];
            Int128 expected = 0;
            int? min = null;
            int? max = null;
            for (var index = 0; index < length; index++)
            {
                values[index] = (index & 1) == 0 ? int.MaxValue : int.MinValue;
                expected += values[index];
                min = Math.Min(min ?? int.MaxValue, values[index]);
                max = Math.Max(max ?? int.MinValue, values[index]);
            }

            ReadOnlyMemory<int>[] batches = [default, values, default];
            var result = await batches.ToAsyncEnumerable().ReduceIntegersAsync(CancellationToken.None);
            await Assert.That(result.Sum).IsEqualTo(expected);
            await Assert.That(result.Count).IsEqualTo((long)length);
            await Assert.That(result.Minimum).IsEqualTo(min);
            await Assert.That(result.Maximum).IsEqualTo(max);
        }
    }

    /// <summary>Rejects null sources and observes cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        IAsyncEnumerable<ReadOnlyMemory<int>> source = null!;
        await Assert.That(async () => await source.ReduceIntegersAsync(CancellationToken.None)).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await AsyncEnumerable.Empty<ReadOnlyMemory<int>>().ReduceIntegersAsync(cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Exercises asynchronously delivered batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Delayed()
    {
        var result = await DelayedBatches().ReduceIntegersAsync(CancellationToken.None);
        await Assert.That(result.Count).IsEqualTo(1L);
    }

    /// <summary>Propagates producer failures after suspended enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProducerFailure() =>
        await Assert.That(static async () => await DelayedBatches(true).ReduceIntegersAsync(CancellationToken.None)).Throws<InvalidOperationException>();

    /// <summary>Disposes suspended producers when batch cancellation throws.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MidBatchCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        await Assert.That(async () => await DelayedBatches(false, cancellation).ReduceIntegersAsync(cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Produces a suspended batch stream.</summary>
    /// <param name="fail">Whether the producer fails.</param>
    /// <param name="cancellation">Cancellation triggered before the batch.</param>
    /// <returns>Integer batches.</returns>
    /// <exception cref="InvalidOperationException">The producer failed.</exception>
    private static async IAsyncEnumerable<ReadOnlyMemory<int>> DelayedBatches(bool fail = false, CancellationTokenSource? cancellation = null)
    {
        await Task.Yield();
        try
        {
            if (cancellation is not null)
            {
                await cancellation.CancelAsync();
            }

            yield return new[] { 1 };
            await Task.Yield();
            if (fail)
            {
                throw new InvalidOperationException();
            }
        }
        finally
        {
            await Task.Yield();
        }
    }
}
