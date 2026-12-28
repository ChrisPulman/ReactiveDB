// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Measures fixed samples without charging occasional runtime work to every operation.</summary>
internal static class AllocationSamples
{
    /// <summary>Number of complete measurements, all of which execute unconditionally.</summary>
    private const int Count = 5;

    /// <summary>Returns the least thread allocation across complete executions of the same operation.</summary>
    /// <param name="operation">Prepared operation with no assertions or setup.</param>
    /// <returns>Least allocated bytes; allocations intrinsic to the operation remain in every sample.</returns>
    internal static long Measure(Action operation)
    {
        var least = long.MaxValue;
        for (var sample = 0; sample < Count; sample++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            operation();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return least;
    }

    /// <summary>Returns the least of complete asynchronous measurements.</summary>
    /// <param name="measure">Operation returning its measured allocation.</param>
    /// <returns>Least allocated bytes.</returns>
    internal static async Task<long> LeastAsync(Func<Task<long>> measure)
    {
        var least = long.MaxValue;
        for (var sample = 0; sample < Count; sample++)
        {
            least = Math.Min(least, await measure());
        }

        return least;
    }
}
