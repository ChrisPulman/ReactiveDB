// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Shared bounds that keep library-owned asynchronous work cancellable and off blocked callers.</summary>
internal static class AsyncWork
{
    /// <summary>Rows scanned between thread-pool yields.</summary>
    internal const int ScanBatch = 1024;

    /// <summary>Items at which an asynchronous sort first moves off the caller.</summary>
    internal const int SortYieldThreshold = 256;

    /// <summary>Rows whose subqueries a mutation evaluates before it leaves the caller. Each subquery can visit a scan batch of its own.</summary>
    internal const int NestedBatch = 32;

    /// <summary>Resumes the remaining work on the thread pool.</summary>
    /// <returns>An awaitable that always completes asynchronously.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static PoolYield Yield() => new(Task.Yield().GetAwaiter());

    /// <summary>Counts one scanned item and reports whether the scan should yield.</summary>
    /// <param name="scanned">Items scanned since the last yield.</param>
    /// <returns>Whether a full batch has been scanned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Scanned(ref int scanned)
    {
        scanned++;
        if (scanned != ScanBatch)
        {
            return false;
        }

        scanned = 0;
        return true;
    }

    /// <summary>Moves a mutation that visits at least one scan batch off the caller before it starts. Smaller mutations do not leave it.</summary>
    /// <param name="visits">Rows, or pairs of rows, that the mutation visits.</param>
    /// <param name="token">Cancels before the first row.</param>
    /// <returns>An awaitable that continues on the thread pool for large mutations.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static PoolDeparture BeforeScan(long visits, CancellationToken token) => new(visits < ScanBatch, token);

    /// <summary>Moves a large sort off the caller before it starts.</summary>
    /// <param name="count">Items to sort.</param>
    /// <param name="token">Cancels before sorting.</param>
    /// <returns>Completion on the thread pool for large inputs.</returns>
    internal static async ValueTask BeforeSortAsync(int count, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (count < SortYieldThreshold)
        {
            return;
        }

        await Yield();
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Sorts small inputs inline and runs large sorts on the thread pool, with cancellation.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">Items to sort.</param>
    /// <param name="comparison">Ordering.</param>
    /// <param name="token">Cancels the sort.</param>
    /// <returns>Completion after sorting.</returns>
    /// <remarks>
    /// Large sorts use <see cref="Task.Run(Action, CancellationToken)"/> rather than a forced yield: on net11.0 a runtime-async
    /// await of a completed task with <see cref="ConfigureAwaitOptions.ForceYielding"/> was seen to continue on the caller.
    /// </remarks>
    internal static async ValueTask SortAsync<T>(List<T> items, Comparison<T> comparison, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (items.Count < SortYieldThreshold)
        {
            Sort(items, comparison, token);
            return;
        }

        await Task.Run(() => Sort(items, comparison, token), token).ConfigureAwait(false);
    }

    /// <summary>Sorts a list and stops comparing once cancellation is requested.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">Items to sort.</param>
    /// <param name="comparison">Ordering.</param>
    /// <param name="token">Cancels the sort.</param>
    /// <exception cref="OperationCanceledException">Cancellation was requested before or during the sort.</exception>
    internal static void Sort<T>(List<T> items, Comparison<T> comparison, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        items.Sort(Guard(comparison, token));
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Sorts an array and stops comparing once cancellation is requested.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">Items to sort.</param>
    /// <param name="comparison">Ordering.</param>
    /// <param name="token">Cancels the sort.</param>
    /// <exception cref="OperationCanceledException">Cancellation was requested before or during the sort.</exception>
    internal static void Sort<T>(T[] items, Comparison<T> comparison, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Array.Sort(items, Guard(comparison, token));
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Short-circuits remaining comparisons after cancellation so the sort finishes quickly and the caller throws.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="comparison">Ordering.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>A comparison that treats all items as equal after cancellation.</returns>
    private static Comparison<T> Guard<T>(Comparison<T> comparison, CancellationToken token) =>
        (left, right) => token.IsCancellationRequested ? 0 : comparison(left, right);

    /// <summary>Counts visited rows and leaves the caller when the limit is reached.</summary>
    /// <param name="Limit">Rows that may run on the caller.</param>
    /// <remarks>
    /// The thread pool can finish the next row before the caller tests whether it is complete. The caller then reads on, so the next
    /// rows leave it again, and each time the pool gives the caller longer to return. The number of attempts is bounded, because a
    /// reader can also return to this thread on purpose.
    /// </remarks>
    internal record struct Departure(int Limit)
    {
        /// <summary>Greatest number of further attempts.</summary>
        internal const int Attempts = 16;

        /// <summary>Visited rows.</summary>
        private long _visited;

        /// <summary>Thread to leave.</summary>
        private int _origin;

        /// <summary>Counts one row.</summary>
        /// <param name="token">Cancels the remaining work.</param>
        /// <returns>An awaitable that continues on the thread pool when the work must leave the caller, and at once otherwise.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal PoolDeparture Visit(CancellationToken token)
        {
            _visited++;
            return new(_visited < Limit || _visited > Limit + Attempts || !Leaves(), token, (int)(_visited - Limit));
        }

        /// <summary>Records the thread at the limit, and afterwards tests whether the work is still on it.</summary>
        /// <returns>Whether to leave the current thread.</returns>
        private bool Leaves()
        {
            if (_visited == Limit)
            {
                _origin = Environment.CurrentManagedThreadId;
                return true;
            }

            return _origin == Environment.CurrentManagedThreadId;
        }
    }

    /// <summary>Continues on the thread pool unless the caller can keep the remaining work.</summary>
    /// <param name="IsCompleted">Whether to continue on the caller.</param>
    /// <param name="Token">Cancels the work after the handoff.</param>
    /// <param name="Attempt">Earlier handoffs after which the work was still on the caller.</param>
    /// <remarks>An asynchronous method cannot replace this awaiter. Its task could complete before the caller tests it, and the caller would then run the remaining work.</remarks>
    internal readonly record struct PoolDeparture(bool IsCompleted, CancellationToken Token, int Attempt = 0) : INotifyCompletion
    {
        /// <summary>Attempt from which the pause no longer grows. The pause is then about one millisecond.</summary>
        private const int LongestPause = 10;

        /// <inheritdoc/>
        public void OnCompleted(Action continuation) =>
            _ = ThreadPool.QueueUserWorkItem(
                static work =>
                {
                    Pause(work.Attempt);
                    work.Continuation();
                },
                (Continuation: continuation, Attempt),
                preferLocal: false);

        /// <summary>Gets the awaiter for this handoff.</summary>
        /// <returns>The current awaiter.</returns>
        internal PoolDeparture GetAwaiter() => this;

        /// <summary>Completes the handoff and observes cancellation.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void GetResult()
        {
            if (!IsCompleted)
            {
                Token.ThrowIfCancellationRequested();
            }
        }

        /// <summary>Gives the caller time to see that the awaited row is not complete. Each further attempt doubles the time.</summary>
        /// <param name="attempt">Earlier attempts.</param>
        private static void Pause(int attempt)
        {
            if (attempt == 0)
            {
                return;
            }

            var pause = TimeSpan.FromMicroseconds(1 << Math.Min(attempt, LongestPause));
            var started = Stopwatch.GetTimestamp();
            var spinner = default(SpinWait);
            while (Stopwatch.GetElapsedTime(started) < pause)
            {
                spinner.SpinOnce(sleep1Threshold: -1);
            }
        }
    }

    /// <summary>Queues scan continuations explicitly, even when runtime async can inline a completed task.</summary>
    /// <param name="Awaiter">The standard yield awaiter, with scheduling delegated to the pool.</param>
    internal readonly record struct PoolYield(YieldAwaitable.YieldAwaiter Awaiter) : INotifyCompletion
    {
        /// <summary>Gets a value indicating whether execution can continue on the caller.</summary>
        internal bool IsCompleted => Awaiter.IsCompleted;

        /// <inheritdoc/>
        public void OnCompleted(Action continuation) =>
            _ = ThreadPool.QueueUserWorkItem(static action => action(), continuation, preferLocal: false);

        /// <summary>Gets the awaiter for this handoff.</summary>
        /// <returns>The current awaiter.</returns>
        internal PoolYield GetAwaiter() => this;

        /// <summary>Completes the handoff without a result.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void GetResult() => Awaiter.GetResult();
    }
}
