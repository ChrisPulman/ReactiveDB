// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Allocation-free mixed decimal and signed 128-bit accumulation.</summary>
internal record struct SqlSum
{
    /// <summary>Ordinary numeric total.</summary>
    private decimal _ordinary;

    /// <summary>Wide integral total.</summary>
    private Int128 _wide;

    /// <summary>Whether a wide value has contributed.</summary>
    private long _wideCount;

    /// <summary>Gets the completed sum.</summary>
    internal readonly object Value
    {
        get
        {
            if (_wideCount == 0)
            {
                return _ordinary;
            }

            return _ordinary == decimal.Truncate(_ordinary)
                ? (object)checked(_wide + checked((Int128)_ordinary))
                : checked((decimal)_wide + _ordinary);
        }
    }

    /// <summary>Reads an average without truncating fractional results.</summary>
    /// <param name="count">Non-null count.</param>
    /// <returns>Average.</returns>
    internal readonly object Average(long count) => _wideCount > 0 ? (object)(((double)_wide + (double)_ordinary) / count) : _ordinary / count;

    /// <summary>Adds or removes an already bound input.</summary>
    /// <param name="value">Numeric value.</param>
    /// <param name="remove">Subtract input.</param>
    internal void Add(object value, bool remove)
    {
        if (value is Int128 wide)
        {
            _wideCount += remove ? -1 : 1;
            _wide = remove ? checked(_wide - wide) : checked(_wide + wide);
            return;
        }

        var number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        _ordinary = remove ? checked(_ordinary - number) : checked(_ordinary + number);
    }

    /// <summary>Merges disjoint aggregate segments.</summary>
    /// <param name="other">Following segment.</param>
    internal void Merge(SqlSum other)
    {
        _ordinary = checked(_ordinary + other._ordinary);
        _wide = checked(_wide + other._wide);
        _wideCount += other._wideCount;
    }
}
