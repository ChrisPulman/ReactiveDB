// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Accumulates fixed-width and arbitrary-precision numeric inputs.</summary>
internal record struct SqlSum
{
    /// <summary>Ordinary numeric total.</summary>
    private decimal _ordinary;

    /// <summary>Wide integral total.</summary>
    private Int128 _wide;

    /// <summary>Whether a wide value has contributed.</summary>
    private long _wideCount;

    /// <summary>Contributions from unsigned 128-bit and arbitrary precision values.</summary>
    private BigInteger _extended;

    /// <summary>Extended operands currently in the window.</summary>
    private long _extendedCount;

    /// <summary>Gets the completed sum.</summary>
    internal readonly object Value => _extendedCount == 0 ? FixedValue : ExtendedValue();

    /// <summary>Gets the ordinary total when no unbounded values have contributed.</summary>
    private readonly object FixedValue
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
    internal readonly object Average(long count)
    {
        if (_extendedCount > 0)
        {
            return ((double)(_extended + _wide) + (double)_ordinary) / count;
        }

        return _wideCount > 0 ? (object)(((double)_wide + (double)_ordinary) / count) : _ordinary / count;
    }

    /// <summary>Adds or removes an already bound input.</summary>
    /// <param name="value">Numeric value.</param>
    /// <param name="remove">Subtract input.</param>
    internal void Add(object value, bool remove)
    {
        if (value is UInt128 or BigInteger)
        {
            _extendedCount += remove ? -1 : 1;
            var numberToAdd = SqlBigNumber.Integer(value);
            _extended = remove ? _extended - numberToAdd : _extended + numberToAdd;
            return;
        }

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
        _extendedCount += other._extendedCount;
        _extended += other._extended;
    }

    /// <summary>Combines the integral and fractional contributions without narrowing the integral total.</summary>
    /// <returns>Exact sum.</returns>
    private readonly object ExtendedValue()
    {
        var integer = _extended + _wide;
        return decimal.IsInteger(_ordinary) ? SqlBigNumber.Checked(integer + new BigInteger(_ordinary)) : SqlDecimalMath.Binary(integer, _ordinary, "+")!;
    }
}
