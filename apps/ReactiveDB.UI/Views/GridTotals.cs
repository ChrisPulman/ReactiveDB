// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>Adds up selected cells.</summary>
internal sealed class GridTotals
{
    /// <summary>Number of cells.</summary>
    private long _cells;

    /// <summary>Cells that are not null.</summary>
    private long _values;

    /// <summary>Cells with a number.</summary>
    private long _numbers;

    /// <summary>Sum of the numbers.</summary>
    private GridNumber _sum = new(0, 0, true);

    /// <summary>Smallest number.</summary>
    private GridNumber _minimum = new(0, 0, true);

    /// <summary>Largest number.</summary>
    private GridNumber _maximum = new(0, 0, true);

    /// <summary>Adds a cell.</summary>
    /// <param name="value">Value, or null.</param>
    internal void Add(object? value)
    {
        _cells++;
        if (value is null)
        {
            return;
        }

        _values++;
        if (GridNumber.From(value) is not { } number)
        {
            return;
        }

        _minimum = _numbers == 0 || number < _minimum ? number : _minimum;
        _maximum = _numbers == 0 || number > _maximum ? number : _maximum;
        _sum = _sum.Plus(number);
        _numbers++;
    }

    /// <summary>Creates the statistics.</summary>
    /// <param name="isPartial">Whether the selection has more cells.</param>
    /// <returns>The statistics so far.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal GridSummary Summarize(bool isPartial) => new(_cells, _values, _numbers, _sum, _minimum, _maximum, isPartial);
}
