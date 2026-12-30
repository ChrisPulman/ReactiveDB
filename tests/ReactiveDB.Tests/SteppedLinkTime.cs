// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace ReactiveDB.Tests;

/// <summary>Clock whose timers run only when the test fires them.</summary>
internal sealed class SteppedLinkTime : TimeProvider
{
    /// <summary>Started timers in their order.</summary>
    private readonly Channel<Timer> _timers = Channel.CreateUnbounded<Timer>();

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Timer(callback, state, dueTime);
        _ = _timers.Writer.TryWrite(timer);
        return timer;
    }

    /// <summary>Waits for the next started timer.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>The timer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ValueTask<Timer> NextTimerAsync(CancellationToken token) => _timers.Reader.ReadAsync(token);

    /// <summary>One started timer.</summary>
    /// <param name="callback">Action of the timer.</param>
    /// <param name="state">Argument of the action.</param>
    /// <param name="dueTime">Requested time.</param>
    internal sealed class Timer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
    {
        /// <summary>Gets the requested time.</summary>
        internal TimeSpan DueTime { get; } = dueTime;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        /// <inheritdoc/>
        public void Dispose()
        {
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        /// <summary>Lets the time of the timer pass.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Fire() => callback(state);
    }
}
