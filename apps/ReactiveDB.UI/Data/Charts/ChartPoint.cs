// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>One mark of a chart.</summary>
/// <param name="X">Horizontal value, or the position of the group.</param>
/// <param name="Y">Value. A missing one is not a number.</param>
/// <param name="Low">Smallest value that the mark stands for.</param>
/// <param name="High">Largest value that the mark stands for.</param>
/// <param name="Count">Number of rows behind the mark.</param>
internal readonly record struct ChartPoint(double X, double Y, double Low, double High, long Count = 1)
{
    /// <summary>Gets the value below which a quarter of the rows lies. Used by box plots.</summary>
    internal double Lower { get; init; } = double.NaN;

    /// <summary>Gets the value above which a quarter of the rows lies. Used by box plots.</summary>
    internal double Upper { get; init; } = double.NaN;

    /// <summary>Gets a value indicating whether the mark has a value.</summary>
    internal bool IsFilled => !double.IsNaN(Y);

    /// <summary>Creates the mark of one row.</summary>
    /// <param name="x">Horizontal value.</param>
    /// <param name="y">Value.</param>
    /// <returns>The mark.</returns>
    internal static ChartPoint At(double x, double y) => new(x, y, y, y);
}
