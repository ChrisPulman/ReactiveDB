// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks asynchronous statistics propagate producer failures and promptly dispose input.</summary>
public sealed class IntegerStatisticsLifetimeTests
{
    /// <summary>Producer exceptions propagate unchanged from every asynchronous statistics overload.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ProducerFailuresDisposeAllEnumerationShapes()
    {
        int[] values = [1];
        var batch = new IntegerBatch(values, null, null);
        await CheckFailure(batch, static async source => { _ = await source.MeasureIntegersAsync(CancellationToken.None); });
        await CheckFailure<ReadOnlyMemory<int>>(values, static async source => { _ = await source.MeasureIntegersAsync(CancellationToken.None); });
        await CheckFailure((batch, batch), static async source => { _ = await source.RegressIntegersAsync(CancellationToken.None); });
    }

    /// <summary>A mismatched pair disposes immediately without requesting a later input batch.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PairMismatchDisposesBeforeAccessingLaterInput()
    {
        var disposed = false;
        var laterAccessed = false;
        var source = MismatchedPairs(() => disposed = true, () => laterAccessed = true);
        await Assert.That(async () => await source.RegressIntegersAsync(CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(disposed).IsTrue();
        await Assert.That(laterAccessed).IsFalse();
    }

    /// <summary>Checks a failing producer with one successfully supplied input.</summary>
    /// <typeparam name="T">Batch representation.</typeparam>
    /// <param name="value">First batch.</param>
    /// <param name="consume">Statistics operation.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckFailure<T>(T value, Func<IAsyncEnumerable<T>, Task> consume)
    {
        var disposed = false;
        var failure = new InvalidOperationException("producer failed");
        var source = FailingSource(value, failure, () => disposed = true);
        var actual = await Assert.That(async () => await consume(source)).Throws<InvalidOperationException>();
        await Assert.That(actual).IsSameReferenceAs(failure);
        await Assert.That(disposed).IsTrue();
    }

    /// <summary>Throws only after one input batch, tracking iterator cleanup.</summary>
    /// <typeparam name="T">Batch representation.</typeparam>
    /// <param name="value">First batch.</param>
    /// <param name="failure">Expected failure.</param>
    /// <param name="disposed">Cleanup observer.</param>
    /// <returns>Failing input.</returns>
    private static async IAsyncEnumerable<T> FailingSource<T>(T value, Exception failure, Action disposed)
    {
        try
        {
            await Task.CompletedTask;
            yield return value;
            throw failure;
        }
        finally
        {
            disposed();
        }
    }

    /// <summary>Supplies an unequal pair followed by a sentinel that must remain untouched.</summary>
    /// <param name="disposed">Cleanup observer.</param>
    /// <param name="later">Observer for requesting later input.</param>
    /// <returns>Regression pairs.</returns>
    private static async IAsyncEnumerable<(IntegerBatch X, IntegerBatch Y)> MismatchedPairs(Action disposed, Action later)
    {
        try
        {
            await Task.CompletedTask;
            int[] values = [1];
            yield return (new IntegerBatch(values, null, null), default);
            later();
            yield return (default, default);
        }
        finally
        {
            disposed();
        }
    }
}
