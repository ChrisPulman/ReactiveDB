// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>A clock that a test moves forward.</summary>
internal sealed class ManualTime : TimeProvider
{
    /// <summary>Timers that run on this clock.</summary>
    private readonly List<ManualTimer> _timers = [];

    /// <summary>Present time.</summary>
    private DateTimeOffset _now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => _now;

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, () => callback(state));
        _ = timer.Change(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    /// <summary>Moves the clock and runs the timers that are due.</summary>
    /// <param name="minutes">Minutes to add.</param>
    internal void Advance(int minutes)
    {
        _now += TimeSpan.FromMinutes(minutes);
        foreach (var timer in _timers)
        {
            timer.RunWhenDue();
        }
    }
}
