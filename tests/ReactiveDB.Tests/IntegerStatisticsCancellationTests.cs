// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks asynchronous integer statistics propagate cancellation and dispose source enumerators.</summary>
public sealed class IntegerStatisticsCancellationTests
{
    /// <summary>The pending source-read scenario.</summary>
    private const string WaitMode = "wait";

    /// <summary>The diagnostic bound for deterministic source gates.</summary>
    private static readonly TimeSpan GateTimeout = TimeSpan.FromSeconds(30);

    /// <summary>All asynchronous entry points observe pending-read and producer-triggered cancellation.</summary>
    /// <param name="api">Public asynchronous overload.</param>
    /// <param name="mode">Source cancellation location.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("batch", "wait")]
    [Arguments("batch", "end")]
    [Arguments("batch", "yield")]
    [Arguments("memory", "wait")]
    [Arguments("memory", "end")]
    [Arguments("memory", "yield")]
    [Arguments("regression", "wait")]
    [Arguments("regression", "end")]
    [Arguments("regression", "yield")]
    public async Task CancellationAndSourceCleanup(string api, string mode)
    {
        switch (api)
        {
            case "batch":
            {
                await CheckAsync<IntegerBatch>(static async (rows, token) => { _ = await rows.MeasureIntegersAsync(token); }, mode);
                break;
            }

            case "memory":
            {
                await CheckAsync<ReadOnlyMemory<int>>(static async (rows, token) => { _ = await rows.MeasureIntegersAsync(token); }, mode);
                break;
            }

            default:
            {
                await CheckAsync<(IntegerBatch X, IntegerBatch Y)>(static async (rows, token) => { _ = await rows.RegressIntegersAsync(token); }, mode);
                break;
            }
        }
    }

    /// <summary>Checks one public overload against a source that tracks its received token and finally block.</summary>
    /// <typeparam name="T">Source batch shape.</typeparam>
    /// <param name="consume">Public statistics operation.</param>
    /// <param name="mode">Source cancellation location.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync<T>(Func<IAsyncEnumerable<T>, CancellationToken, Task> consume, string mode)
    {
        using var cancellation = new CancellationTokenSource();
        var source = new Source<T>(cancellation, mode);
        var pending = consume(source.Rows(), cancellation.Token);
        if (mode == WaitMode)
        {
            await source.Waiting.Task.WaitAsync(GateTimeout);
            await cancellation.CancelAsync();
        }

        await Assert.That(async () => await pending.WaitAsync(GateTimeout)).Throws<OperationCanceledException>();
        await Assert.That(source.Received.CanBeCanceled).IsTrue();
        await Assert.That(source.Received.IsCancellationRequested).IsTrue();
        await Assert.That(source.Disposed).IsTrue();
    }

    /// <summary>Yields empty batches before canceling or awaiting forwarded cancellation.</summary>
    /// <typeparam name="T">Batch shape.</typeparam>
    /// <param name="cancellation">Cancellation source controlled by the test.</param>
    /// <param name="mode">Where the source triggers or awaits cancellation.</param>
    private sealed class Source<T>(CancellationTokenSource cancellation, string mode)
    {
        /// <summary>Gets the signal that a pending read has received the forwarded token.</summary>
        internal TaskCompletionSource<bool> Waiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the token received by the source enumerator.</summary>
        internal CancellationToken Received { get; private set; }

        /// <summary>Gets a value indicating whether source cleanup executed.</summary>
        internal bool Disposed { get; private set; }

        /// <summary>Produces a deterministic cancellation scenario without timed sleeps.</summary>
        /// <param name="token">Forwarded enumeration cancellation.</param>
        /// <returns>The source batches.</returns>
        internal async IAsyncEnumerable<T> Rows([EnumeratorCancellation] CancellationToken token = default)
        {
            Received = token;
            try
            {
                yield return default!;
                if (mode == WaitMode)
                {
                    _ = Waiting.TrySetResult(true);
                    await Task.Delay(Timeout.Infinite, token);
                }
                else
                {
                    await cancellation.CancelAsync();
                    if (mode != "end")
                    {
                        yield return default!;
                    }
                }
            }
            finally
            {
                Disposed = true;
            }
        }
    }
}
