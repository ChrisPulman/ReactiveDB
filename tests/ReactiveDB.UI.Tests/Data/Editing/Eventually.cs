// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Waits for work that runs in the background.</summary>
internal static class Eventually
{
    /// <summary>Seconds after which a test gives up.</summary>
    private const int Limit = TestHangGuard.Seconds;

    /// <summary>Milliseconds between two checks.</summary>
    private const int Interval = 5;

    /// <summary>Waits until a condition holds.</summary>
    /// <param name="condition">Condition.</param>
    /// <returns>Completion of the wait.</returns>
    /// <exception cref="TimeoutException">The condition did not hold in time.</exception>
    internal static async Task HoldsAsync(Func<bool> condition)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(Limit));
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Interval));
        while (!condition())
        {
            if (stop.IsCancellationRequested)
            {
                throw new TimeoutException("The condition did not hold in time.");
            }

            _ = await timer.WaitForNextTickAsync(CancellationToken.None);
        }
    }
}
