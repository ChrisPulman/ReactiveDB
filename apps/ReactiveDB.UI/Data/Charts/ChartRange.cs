// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>A visible part of the horizontal axis.</summary>
/// <param name="From">First value.</param>
/// <param name="To">Last value.</param>
internal readonly record struct ChartRange(double From, double To)
{
    /// <summary>Gets the length.</summary>
    internal double Length => To - From;

    /// <summary>Tells whether a value is inside.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Whether it is visible.</returns>
    internal bool Contains(double value) => value >= From && value <= To;
}
