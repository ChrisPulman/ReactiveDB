// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exact statistics of non-null signed 64-bit inputs.</summary>
/// <param name="Sum">Exact sum, zero for no inputs.</param>
/// <param name="Count">Number of non-null inputs.</param>
/// <param name="Minimum">Smallest input, or null for no inputs.</param>
/// <param name="Maximum">Largest input, or null for no inputs.</param>
internal readonly record struct Int64Reduction(Int128 Sum, long Count, long? Minimum, long? Maximum)
{
    /// <summary>Gets the decimal average, or null for no inputs.</summary>
    /// <exception cref="OverflowException">The sum is outside the decimal range.</exception>
    internal decimal? Average => Count == 0 ? null : (decimal)Sum / Count;
}
