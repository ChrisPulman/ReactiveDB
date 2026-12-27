// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Shared bounds that keep library-owned asynchronous work cancellable and off blocked callers.</summary>
internal static class AsyncWork
{
    /// <summary>Rows scanned between thread-pool yields.</summary>
    internal const int ScanBatch = 1024;

    /// <summary>Items at which an asynchronous sort first moves off the caller.</summary>
    internal const int SortYieldThreshold = 256;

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
