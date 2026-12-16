// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Async;

namespace ReactiveDB.Tests;

/// <summary>Counts source lifetimes across overlapping cold subscriptions.</summary>
public sealed class SubscriptionLifetimeTests
{
    /// <summary>Repeated subscription rounds.</summary>
    private const int Rounds = 128;

    /// <summary>Overlapping enumerators per round.</summary>
    private const int Subscribers = 2;

    /// <summary>Verifies the adapters release every enumerator on success and callback failure.</summary>
    /// <param name="callback">Use the asynchronous callback adapter.</param>
    /// <param name="fail">Fail each callback after its source has started.</param>
    /// <param name="insert">Use the atomic insertion adapter.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(true, false, false)]
    [Arguments(true, true, false)]
    [Arguments(false, false, true)]
    public async Task ConcurrentLifetimes(bool callback, bool fail, bool insert)
    {
        for (var round = 0; round < Rounds; round++)
        {
            await CheckRoundAsync(callback, fail, insert);
        }
    }

    /// <summary>Disposal cancels pending enumeration and releases the source immediately.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposePending()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var signal = Rows().ToSignal(timeout.Token);
        using (signal.Subscribe(new Observer(entered)))
        {
            await entered.Task.WaitAsync(timeout.Token);
        }

        await released.Task.WaitAsync(timeout.Token);
        await Assert.That(timeout.IsCancellationRequested).IsFalse();

        async IAsyncEnumerable<int> Rows([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
        {
            try
            {
                yield return 1;
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            finally
            {
                _ = released.TrySetResult();
            }
        }
    }

    /// <summary>Coordinates a pair of independent subscriptions to one cold signal.</summary>
    /// <param name="callback">Use a row callback.</param>
    /// <param name="fail">Throw from the callback.</param>
    /// <param name="insert">Insert the two source rows.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckRoundAsync(bool callback, bool fail, bool insert)
    {
        var active = 0;
        var arrived = 0;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var source = Rows();
        var signal = source.ToSignal(deadline.Token);
        var table = new Table<int, int>(static item => item);
        var completion = insert ? source.InsertInto(table).AsSignal() : source.ForEachSignal((_, _) => fail
            ? ValueTask.FromException(new InvalidOperationException("callback"))
            : ValueTask.CompletedTask).AsSignal();
        var consumers = Task.WhenAll(ConsumeAsync(), ConsumeAsync());
        await ready.Task.WaitAsync(deadline.Token);
        await Assert.That(Volatile.Read(ref active)).IsEqualTo(Subscribers);
        release.SetResult();
        await consumers.WaitAsync(deadline.Token);
        await Assert.That(Volatile.Read(ref active)).IsEqualTo(0);
        await Assert.That(table.Current.Rows.Count).IsEqualTo(insert ? Subscribers : 0);

        async Task ConsumeAsync()
        {
            if (fail)
            {
                await Assert.That(async () => await completion.CollectArrayAsync()).Throws<InvalidOperationException>();
            }
            else if (callback || insert)
            {
                _ = await completion.CollectArrayAsync();
            }
            else
            {
                var values = await signal.CollectArrayAsync();
                await Assert.That(values.Length).IsEqualTo(1);
            }
        }

        async IAsyncEnumerable<int> Rows()
        {
            _ = Interlocked.Increment(ref active);
            try
            {
                var key = Interlocked.Increment(ref arrived);
                if (key == Subscribers)
                {
                    ready.SetResult();
                }

                await release.Task.WaitAsync(deadline.Token);
                yield return key;
            }
            finally
            {
                _ = Interlocked.Decrement(ref active);
            }
        }
    }

    /// <summary>Signals delivery of the first element.</summary>
    /// <param name="entered">First notification.</param>
    private sealed class Observer(TaskCompletionSource entered) : IObserver<int>
    {
        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void OnNext(int value) => entered.TrySetResult();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => entered.TrySetException(error);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => entered.TrySetCanceled();
    }
}
