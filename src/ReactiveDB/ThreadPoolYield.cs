// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>A single-use awaitable that always suspends and resumes on the thread pool.</summary>
/// <remarks>
/// Used instead of awaiting a completed task with <see cref="ConfigureAwaitOptions.ForceYielding"/>, which runtime-async
/// methods on net11.0 were seen to continue inline on the caller.
/// </remarks>
internal sealed class ThreadPoolYield : INotifyCompletion
{
    /// <summary>Whether the continuation has been queued.</summary>
    private bool _queued;

    /// <summary>Gets a value indicating whether the continuation has been queued; false until the await suspends.</summary>
    internal bool IsCompleted => _queued;

    /// <summary>Gets the awaiter.</summary>
    /// <returns>This awaitable.</returns>
    internal ThreadPoolYield GetAwaiter() => this;

    /// <summary>Ends the await.</summary>
    /// <exception cref="InvalidOperationException">The awaiter was not suspended first.</exception>
    internal void GetResult()
    {
        if (!_queued)
        {
            throw new InvalidOperationException("The thread-pool yield was not awaited.");
        }
    }

    /// <summary>Queues the continuation to the thread pool.</summary>
    /// <param name="continuation">The rest of the awaiting method.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void INotifyCompletion.OnCompleted(Action continuation)
    {
        _queued = true;
        _ = ThreadPool.QueueUserWorkItem(static resume => resume(), continuation, preferLocal: false);
    }
}
