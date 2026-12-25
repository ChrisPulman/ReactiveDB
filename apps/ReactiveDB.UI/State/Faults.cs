// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.State;

/// <summary>Reports exceptions that nothing else caught, so that a mistake in one button does not end the application and lose unsaved work.</summary>
/// <param name="work">Shows the message.</param>
/// <param name="clock">Measures how often it happens.</param>
internal sealed class Faults(WorkTracker work, TimeProvider clock)
{
    /// <summary>Number of exceptions in <see cref="Span"/> after which the application no longer works.</summary>
    internal const int Limit = 20;

    /// <summary>Time in which the exceptions are counted.</summary>
    internal static readonly TimeSpan Span = TimeSpan.FromSeconds(10);

    /// <summary>Exceptions that were reported. A task that nobody reads can deliver the same one again much later.</summary>
    private readonly ConditionalWeakTable<Exception, Faults> _reported = [];

    /// <summary>Times of the latest exceptions.</summary>
    private readonly Queue<long> _times = new(Limit);

    /// <summary>Reports an exception.</summary>
    /// <param name="error">Exception.</param>
    /// <returns>Whether the application can continue. It cannot when the same thing fails again and again, such as the layout of the window.</returns>
    internal bool Report(Exception error)
    {
        var now = clock.GetTimestamp();
        while (_times.Count != 0 && clock.GetElapsedTime(_times.Peek(), now) > Span)
        {
            _ = _times.Dequeue();
        }

        if (_times.Count == Limit)
        {
            return false;
        }

        _times.Enqueue(now);
        _ = _reported.TryAdd(error, this);
        work.Fail($"This did not work: {ErrorText.For(error)}\n\nYou can continue. If it happens again, report it with this text:\n{error}");
        return true;
    }

    /// <summary>Reports an exception of a task that nobody waited for. Libraries leave such tasks behind too, for example when a connection breaks, and those are ignored.</summary>
    /// <param name="error">Exception.</param>
    internal void ReportIgnored(Exception error)
    {
        if (_reported.TryGetValue(error, out _))
        {
            return;
        }

        if (error.StackTrace?.Contains($"{nameof(ReactiveDB)}.{nameof(UI)}", StringComparison.Ordinal) is true && error is not (OperationCanceledException or ObjectDisposedException))
        {
            _ = Report(error);
        }
    }
}
