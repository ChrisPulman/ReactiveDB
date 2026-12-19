// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Statistics of non-null double inputs.</summary>
/// <param name="Sum">Sum accumulated in logical order, zero for no inputs.</param>
/// <param name="Count">Number of non-null inputs.</param>
/// <param name="Minimum">First smallest input under SQL ordering, or null for no inputs.</param>
/// <param name="Maximum">First largest input under SQL ordering, or null for no inputs.</param>
internal readonly record struct DoubleReduction(double Sum, long Count, double? Minimum, double? Maximum)
{
    /// <summary>Gets the average, or null for no inputs.</summary>
    internal double? Average => Count == 0 ? null : Sum / Count;
}
