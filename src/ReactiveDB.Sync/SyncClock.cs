// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Sync;

/// <summary>Limits remote Lamport clocks, so that one change cannot use up the clock of every replica.</summary>
/// <remarks>
/// Every correct edit advances the largest known clock by one, so a correct clock never exceeds the number of all edits. The limit starts far
/// above any possible number of edits and grows faster than replicas can edit. A change at the limit therefore leaves room for all later edits,
/// and a change that one replica accepts is acceptable to every other replica as soon as its wall clock has reached the same time.
/// </remarks>
internal static class SyncClock
{
    /// <summary>Limit of a computer whose wall clock is not set. One million edits each second reach it after 142 years.</summary>
    private const long Base = 1L << 52;

    /// <summary>Growth of the limit in each second since 1970-01-01 UTC.</summary>
    private const long Rate = 1L << 20;

    /// <summary>Clocks that local edits may be ahead of the limit, about one hour of growth.</summary>
    private const long Margin = 1L << 32;

    /// <summary>Gets the largest clock that a remote change can have now.</summary>
    /// <param name="time">Wall clock.</param>
    /// <returns>Inclusive limit, which never decreases while the wall clock advances.</returns>
    internal static long Limit(TimeProvider time) => Base + (Rate * Math.Max(0, time.GetUtcNow().ToUnixTimeSeconds()));

    /// <summary>Advances the clock for a local edit.</summary>
    /// <param name="clock">Largest known clock.</param>
    /// <param name="time">Wall clock.</param>
    /// <returns>Clock of the edit.</returns>
    /// <exception cref="OverflowException">The history of an earlier version contains a clock that other replicas refuse.</exception>
    internal static long Next(long clock, TimeProvider time) => clock > Limit(time) + Margin
        ? throw new OverflowException("The history contains an unreasonable clock, so other replicas would refuse every later edit.")
        : clock + 1;
}
