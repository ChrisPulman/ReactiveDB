// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation at input batch and terminal move boundaries.</summary>
public sealed class IntegerWindowBoundaryTests
{
    /// <summary>Single logical row in the first batch.</summary>
    private static readonly int[] Values = [1];

    /// <summary>Cancellation after a batch's final output prevents another source move.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationAfterLastBatchRowPreventsNextInputMove()
    {
        using var cancellation = new CancellationTokenSource();
        var advanced = false;
        var disposed = false;
        var source = IgnoringSource(() => advanced = true, () => disposed = true);
        await using (var windows = source.WindowsAsync(0, 0, cancellation.Token).GetAsyncEnumerator())
        {
            await Assert.That(await windows.MoveNextAsync()).IsTrue();
            await Assert.That(windows.Current.Sum).IsEqualTo((long?)1L);
            await cancellation.CancelAsync();
            await Assert.That(async () => await windows.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(advanced).IsFalse();
        await Assert.That(disposed).IsTrue();
    }

    /// <summary>Cancellation during a terminal source move is observed even without pending tail rows.</summary>
    /// <param name="hasRow">Whether the source emits one already-completed frame before ending.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationOnTerminalFalseMoveIsObserved(bool hasRow)
    {
        using var cancellation = new CancellationTokenSource();
        var disposed = false;
        var source = CancelOnEnd(cancellation, hasRow, () => disposed = true);
        await using (var windows = source.WindowsAsync(0, 0, cancellation.Token).GetAsyncEnumerator())
        {
            if (hasRow)
            {
                await Assert.That(await windows.MoveNextAsync()).IsTrue();
            }

            await Assert.That(async () => await windows.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
        await Assert.That(disposed).IsTrue();
    }

    /// <summary>Ignores cancellation to expose an unwanted input move after the first batch.</summary>
    /// <param name="advanced">Records entry to the second move.</param>
    /// <param name="disposed">Records source cleanup.</param>
    /// <returns>Two independent logical batches.</returns>
    private static async IAsyncEnumerable<IntegerBatch> IgnoringSource(Action advanced, Action disposed)
    {
        await Task.CompletedTask;
        try
        {
            yield return new(Values, null, null);
            advanced();
            yield return new(Values, null, null);
        }
        finally
        {
            disposed();
        }
    }

    /// <summary>Cancels while successfully completing the final input move.</summary>
    /// <param name="cancellation">Consumer-visible cancellation source.</param>
    /// <param name="hasRow">Whether to emit one batch.</param>
    /// <param name="disposed">Records source cleanup.</param>
    /// <returns>A source whose terminal false move cancels the operation.</returns>
    private static async IAsyncEnumerable<IntegerBatch> CancelOnEnd(CancellationTokenSource cancellation, bool hasRow, Action disposed)
    {
        try
        {
            if (hasRow)
            {
                yield return new(Values, null, null);
            }

            await cancellation.CancelAsync();
        }
        finally
        {
            disposed();
        }
    }
}
