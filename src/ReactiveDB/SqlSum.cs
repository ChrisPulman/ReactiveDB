// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Accumulates fixed-width and arbitrary-precision numeric inputs.</summary>
internal record struct SqlSum
{
    /// <summary>Exact SQL decimal contributions.</summary>
    private SqlExactSum _exact;

    /// <summary>Floating contributions outside decimal range.</summary>
    private SqlFloatingTail _tail;

    /// <summary>Ordinary numeric total.</summary>
    private decimal _ordinary;

    /// <summary>Wide integral total.</summary>
    private Int128 _wide;

    /// <summary>Whether a wide value has contributed.</summary>
    private long _wideCount;

    /// <summary>Extended operands currently in the window.</summary>
    private long _extendedCount;

    /// <summary>Gets a value indicating whether nothing changed the total. Decimal equality ignores the scale of a zero.</summary>
    internal readonly bool IsEmpty => this == default && _ordinary.Scale == 0;

    /// <summary>Gets the completed sum.</summary>
    internal readonly object Value => _tail.HasValue ? _tail.Total(Subtotal) : Subtotal;

    /// <summary>Gets the sum before floating contributions outside decimal range.</summary>
    private readonly object Subtotal => _exact.Count > 0 ? _exact.Value(_ordinary, (BigInteger)_wide) : NonDecimalValue;

    /// <summary>Gets the total without exact decimal contributions.</summary>
    private readonly object NonDecimalValue => _extendedCount == 0 ? FixedValue : ExtendedValue();

    /// <summary>Gets the ordinary total when no unbounded values have contributed.</summary>
    private readonly object FixedValue
    {
        get
        {
            if (_wideCount == 0)
            {
                return _ordinary;
            }

            if (!_exact.Integral.IsZero)
            {
                return SpilledValue();
            }

            return _ordinary == decimal.Truncate(_ordinary)
                ? (object)checked(_wide + checked((Int128)_ordinary))
                : checked((decimal)_wide + _ordinary);
        }
    }

    /// <summary>Restores a total captured by <see cref="Save"/>.</summary>
    /// <param name="cells">Captured cells.</param>
    /// <returns>Equivalent total that accepts further inputs.</returns>
    internal static SqlSum Load(object?[] cells) => new()
    {
        _exact = SqlExactSum.Load((object?[])cells[0]!),
        _tail = SqlFloatingTail.Load((object?[])cells[1]!),
        _ordinary = (decimal)cells[2]!,
        _wide = (Int128)cells[3]!,
        _wideCount = (long)cells[4]!,
        _extendedCount = (long)cells[5]!,
    };

    /// <summary>Captures every component without rounding or finishing the total.</summary>
    /// <returns>Cells accepted by the transient row encoding.</returns>
    internal readonly object?[] Save() => [_exact.Save(), _tail.Save(), _ordinary, _wide, _wideCount, _extendedCount];

    /// <summary>Reads an average without truncating fractional results.</summary>
    /// <param name="count">Non-null count.</param>
    /// <returns>Average.</returns>
    internal readonly object Average(long count)
    {
        if (_tail.HasValue)
        {
            return _tail.Total(Subtotal, count);
        }

        if (_exact.Count > 0)
        {
            return _exact.Average(_ordinary, (BigInteger)_wide, count);
        }

        if (_extendedCount > 0)
        {
            return ((double)(_exact.Integral + _wide) + SqlRealNumber.FromDecimal(_ordinary)) / count;
        }

        if (!_exact.Integral.IsZero)
        {
            return SqlIntegerRatio.Divide(_exact.Integral + _wide, count) + ((double)_ordinary / count);
        }

        return _wideCount > 0 ? (object)(((double)_wide + SqlRealNumber.FromDecimal(_ordinary)) / count) : _ordinary / count;
    }

    /// <summary>Adds or removes an already bound input.</summary>
    /// <param name="value">Numeric value.</param>
    /// <param name="remove">Subtract input.</param>
    internal void Add(object value, bool remove)
    {
        if (value is ExactDecimal exact)
        {
            _exact.Add(exact, remove);
            return;
        }

        if (value is UInt128 or BigInteger)
        {
            _extendedCount += remove ? -1 : 1;
            _exact.AddInteger(SqlBigNumber.Integer(value), remove);
            return;
        }

        if (value is Int128 wide)
        {
            _wideCount += remove ? -1 : 1;
            AddWide(wide, remove);
            return;
        }

        AddConvertible(value, remove);
    }

    /// <summary>Merges disjoint aggregate segments.</summary>
    /// <param name="other">Following segment.</param>
    internal void Merge(SqlSum other)
    {
        if (other._exact.Count != 0 || other._extendedCount != 0 || !other._exact.Integral.IsZero)
        {
            _exact.Merge(other._exact);
        }

        _tail.Merge(other._tail);
        AddOrdinary(other._ordinary);
        AddWide(other._wide, false);
        _wideCount += other._wideCount;
        _extendedCount += other._extendedCount;
    }

    /// <summary>Applies the rounding policy of the source number.</summary>
    /// <param name="value">Convertible number.</param>
    /// <param name="remove">Subtract the contribution.</param>
    private void AddConvertible(object value, bool remove)
    {
        if (value is double or float && _tail.TryAdd(SqlWideMath.ToDouble(value), remove))
        {
            return;
        }

        if (value is double or float)
        {
            AddReal(SqlWideMath.ToDouble(value), remove);
            return;
        }

        var number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);

        AddOrdinary(remove ? -number : number);
    }

    /// <summary>Accumulates a floating value with the ordered decimal rounding of vector reductions.</summary>
    /// <param name="value">Value inside the decimal range, or a nonfinite value.</param>
    /// <param name="remove">Whether the value leaves a window frame.</param>
    private void AddReal(double value, bool remove)
    {
        var number = SqlRealNumber.ToDecimal(value);
        try
        {
            _ordinary += remove ? -number : number;
        }
        catch (OverflowException)
        {
            _tail.Spill(value, remove);
        }
    }

    /// <summary>Accumulates a 128-bit integer and keeps totals that leave its range.</summary>
    /// <param name="value">Integer value.</param>
    /// <param name="remove">Whether the value leaves a window frame.</param>
    private void AddWide(Int128 value, bool remove)
    {
        try
        {
            _wide = remove ? checked(_wide - value) : checked(_wide + value);
        }
        catch (OverflowException)
        {
            _exact.AddInteger(value, remove);
        }
    }

    /// <summary>Finalizes integers whose running total left the 128-bit range.</summary>
    /// <returns>Total inside the supported range.</returns>
    private readonly object SpilledValue()
    {
        var total = _exact.Integral + _wide;
        return decimal.IsInteger(_ordinary) ? checked((Int128)(total + new BigInteger(_ordinary))) : SqlDecimalMath.Binary(total, _ordinary, "+")!;
    }

    /// <summary>Preserves the subtotal when CLR decimal overflows or silently drops fractional digits.</summary>
    /// <param name="number">Signed contribution.</param>
    private void AddOrdinary(decimal number)
    {
        try
        {
            var sum = _ordinary + number;
            if (sum.Scale >= Math.Max(_ordinary.Scale, number.Scale))
            {
                _ordinary = sum;
                return;
            }
        }
        catch (OverflowException)
        {
            Promote(number);
            return;
        }

        Promote(number);
    }

    /// <summary>Spills the previous subtotal into the wider accumulator without rounding.</summary>
    /// <param name="number">First contribution of the new subtotal.</param>
    private void Promote(decimal number)
    {
        var (coefficient, scale) = SqlExactDecimal.Parts(_ordinary);
        _exact.Add(new((Int128)coefficient, scale), false);
        _ordinary = number;
    }

    /// <summary>Combines the integral and fractional contributions without narrowing the integral total.</summary>
    /// <returns>Exact sum.</returns>
    private readonly object ExtendedValue()
    {
        var integer = _exact.Integral + _wide;
        return decimal.IsInteger(_ordinary) ? SqlBigNumber.Checked(integer + new BigInteger(_ordinary)) : SqlDecimalMath.Binary(integer, _ordinary, "+")!;
    }
}
