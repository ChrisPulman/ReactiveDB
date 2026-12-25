// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Tests.State;

/// <summary>A clock with one timer that a test moves forward.</summary>
internal sealed class ManualTime : TimeProvider
{
    /// <summary>Runs the timer callback.</summary>
    private Action? _tick;

    /// <summary>Current time in ticks.</summary>
    private long _now;

    /// <summary>Whether the timer is active.</summary>
    private bool _isActive;

    /// <summary>Time of the next callback.</summary>
    private long _due;

    /// <summary>Time between two callbacks.</summary>
    private long _period;

    /// <inheritdoc/>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>Gets the time until the timer runs, or null when it is not active.</summary>
    internal TimeSpan? Due => _isActive ? TimeSpan.FromTicks(_due - _now) : null;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override long GetTimestamp() => _now;

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        _tick = () => callback(state);
        return new Timer(this);
    }

    /// <summary>Moves the clock by whole seconds and runs the timer when it is due.</summary>
    /// <param name="seconds">Seconds to pass.</param>
    internal void Advance(int seconds)
    {
        for (var second = 0; second < seconds; second++)
        {
            _now += TimeSpan.TicksPerSecond;
            if (!_isActive || _now < _due)
            {
                continue;
            }

            _due = _now + _period;
            _tick!();
        }
    }

    /// <summary>The only timer of the clock.</summary>
    /// <param name="owner">Clock.</param>
    private sealed class Timer(ManualTime owner) : ITimer
    {
        /// <inheritdoc/>
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            owner._isActive = dueTime != Timeout.InfiniteTimeSpan;
            owner._due = owner._now + dueTime.Ticks;
            owner._period = period.Ticks;
            return true;
        }

        /// <inheritdoc/>
        public void Dispose() => owner._isActive = false;

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
