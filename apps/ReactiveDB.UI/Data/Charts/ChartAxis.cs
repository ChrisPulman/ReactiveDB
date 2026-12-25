// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>One axis of a chart.</summary>
/// <param name="Kind">How values are placed.</param>
/// <param name="Title">What the values are.</param>
/// <param name="Minimum">Smallest value.</param>
/// <param name="Maximum">Largest value.</param>
internal sealed record ChartAxis(AxisKind Kind, string Title, double Minimum, double Maximum)
{
    /// <summary>Space beside the first and the last group.</summary>
    private const double Half = 0.5;

    /// <summary>Gets the names of the groups, or an empty list for a continuous axis.</summary>
    internal string[] Categories { get; init; } = [];

    /// <summary>Gets the width of the range that one mark covers, or zero.</summary>
    internal double Step { get; init; }

    /// <summary>Gets a value indicating whether fractions have no meaning, such as beside a number of rows.</summary>
    internal bool IsWhole { get; init; }

    /// <summary>Gets the covered length.</summary>
    internal double Length => Maximum - Minimum;

    /// <summary>Creates an axis of groups.</summary>
    /// <param name="title">What the groups are.</param>
    /// <param name="names">Group names in display order.</param>
    /// <returns>The axis.</returns>
    internal static ChartAxis Of(string title, string[] names) => new(AxisKind.Category, title, -Half, Math.Max(1, names.Length) - Half) { Categories = names };
}
