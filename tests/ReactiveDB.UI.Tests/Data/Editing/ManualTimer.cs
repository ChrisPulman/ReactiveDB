// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>A timer that runs when the test moves its clock.</summary>
/// <param name="time">Clock.</param>
/// <param name="run">Work.</param>
internal sealed class ManualTimer(TimeProvider time, Action run) : ITimer
{
    /// <summary>Time of the next run, or null.</summary>
    private DateTimeOffset? _due;

    /// <inheritdoc/>
    public bool Change(TimeSpan dueTime, TimeSpan period)
    {
        _due = dueTime == Timeout.InfiniteTimeSpan ? null : time.GetUtcNow() + dueTime;
        return true;
    }

    /// <inheritdoc/>
    public void Dispose() => _due = null;

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Runs the work when its time has come.</summary>
    internal void RunWhenDue()
    {
        if (_due is null || _due > time.GetUtcNow())
        {
            return;
        }

        _due = null;
        run();
    }
}
