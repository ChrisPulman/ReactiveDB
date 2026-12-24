// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Statistics for an inclusive integer window.</summary>
/// <param name="RowCount">Number of rows in the window, including nulls.</param>
/// <param name="Count">Number of non-null values in the window.</param>
/// <param name="Sum">Sum of non-null values, or null when none exist.</param>
/// <param name="Minimum">Smallest non-null value, or null when none exist.</param>
/// <param name="Maximum">Largest non-null value, or null when none exist.</param>
[System.Diagnostics.DebuggerDisplay("RowCount = {RowCount}, Count = {Count}, Sum = {Sum}")]
public readonly record struct IntegerWindow(int RowCount, int Count, long? Sum, int? Minimum, int? Maximum)
{
    /// <summary>Gets the mean of non-null values, or null when none exist.</summary>
    public double? Average => Count > 0 && Sum is { } sum ? (double)sum / Count : null;
}
