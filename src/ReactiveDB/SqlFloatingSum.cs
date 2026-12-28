// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Sums the exact numbers of floating values, with a tail for exceptional magnitudes.</summary>
internal record struct SqlFloatingSum
{
    /// <summary>Scaled integers accumulated before the first decimal rounding.</summary>
    private Int128 _units;

    /// <summary>Fractional scale of the units.</summary>
    private int _scale;

    /// <summary>Whether the subtotal moved to decimal arithmetic.</summary>
    private bool _spilled;

    /// <summary>Subtotal after the scaled integers no longer fit in a decimal.</summary>
    private decimal _ordinary;

    /// <summary>Floating values requiring extended range or precision.</summary>
    private SqlFloatingTail _tail;

    /// <summary>Gets the completed sum in its appropriate numeric domain.</summary>
    internal readonly object Value => _tail.HasValue ? _tail.Total(Ordinary) : (object)Ordinary;

    /// <summary>Gets the subtotal of the values in the decimal range.</summary>
    private readonly decimal Ordinary => _spilled ? _ordinary : SqlRealNumber.FromUnits(_units, _scale);

    /// <summary>Accumulates one floating value without discarding exceptional magnitudes.</summary>
    /// <param name="value">Non-null floating input.</param>
    internal void Add(double value)
    {
        if (_tail.TryAdd(value, false) || (!_spilled && SqlRealNumber.TryAdd(value, ref _units, ref _scale)))
        {
            return;
        }

        // The decimal addition rounds exactly as the row engine does.
        _ordinary = Ordinary;
        _spilled = true;
        var number = SqlRealNumber.ToDecimal(value);
        try
        {
            _ordinary += number;
        }
        catch (OverflowException)
        {
            _tail.Spill(value, false);
        }
    }

    /// <summary>Completes a mean after combining the ordinary sum and floating tail.</summary>
    /// <param name="count">Positive non-null input count.</param>
    /// <returns>The average in the completed numeric domain.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal readonly object Average(long count) => _tail.HasValue ? _tail.Total(Ordinary, count) : (object)(Ordinary / count);
}
