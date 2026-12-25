// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views;

/// <summary>
/// Writes the values of cells, and remembers which columns contain times of day. A date without a time is shown as a day only, but among times midnight is written out:
/// "2026-01-01" below "2025-12-31 23:59:59" looks like a value of another type.
/// </summary>
internal sealed class GridMoments
{
    /// <summary>Columns in which a time was seen.</summary>
    private readonly HashSet<int> _columns = [];

    /// <summary>Gets or sets a function that writes some numbers in another way, for example with separators, and returns null for the others. Copied and exported values stay exact.</summary>
    internal Func<int, object?, string?>? Writer { get; set; }

    /// <summary>Forgets every column.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Clear() => _columns.Clear();

    /// <summary>Learns from a value.</summary>
    /// <param name="column">Column of the result.</param>
    /// <param name="value">Value in the column.</param>
    /// <returns>Whether days of this column have to be drawn again.</returns>
    internal bool Learn(int column, object? value) => value is DateTime time && TimeOnly.FromDateTime(time) != TimeOnly.MinValue && _columns.Add(column);

    /// <summary>Formats a value for a cell.</summary>
    /// <param name="column">Column of the result.</param>
    /// <param name="value">Stored value.</param>
    /// <returns>One line.</returns>
    internal string Preview(int column, object? value) => value is DateTime time && _columns.Contains(column)
        ? time.ToString(CellTime.Moment, CultureInfo.InvariantCulture)
        : Writer?.Invoke(column, value) ?? CellText.Preview(value);
}
