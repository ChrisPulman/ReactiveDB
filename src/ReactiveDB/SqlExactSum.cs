// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Retains exact decimal contributions during aggregation and sliding removal.</summary>
internal record struct SqlExactSum
{
    /// <summary>Accumulated unscaled coefficient.</summary>
    private BigInteger _coefficient;

    /// <summary>Scale shared by the accumulated coefficient.</summary>
    private int _scale;

    /// <summary>Gets whether exact decimal operands remain.</summary>
    internal long Count { get; private set; }

    /// <summary>Gets the unscaled sum when only extended integers remain.</summary>
    internal readonly BigInteger Integral => _coefficient;

    /// <summary>Restores contributions captured by <see cref="Save"/>.</summary>
    /// <param name="cells">Captured cells.</param>
    /// <returns>Equivalent accumulator.</returns>
    internal static SqlExactSum Load(ReadOnlySpan<object?> cells) =>
        new() { _coefficient = (BigInteger)cells[0]!, _scale = (int)cells[1]!, Count = (long)cells[2]! };

    /// <summary>Shares the accumulator between wide unsigned integers and exact decimals.</summary>
    /// <param name="value">Unscaled integer.</param>
    /// <param name="remove">Whether to subtract.</param>
    internal void AddInteger(BigInteger value, bool remove)
    {
        if (_scale != 0)
        {
            value *= SqlExactDecimal.Power(_scale);
        }

        _coefficient = remove ? _coefficient - value : _coefficient + value;
    }

    /// <summary>Adds or removes an exact operand.</summary>
    /// <param name="value">Operand.</param>
    /// <param name="remove">Whether to subtract.</param>
    internal void Add(ExactDecimal value, bool remove)
    {
        Combine(value.Coefficient, value.Scale, remove);
        Count += remove ? -1 : 1;
        if (Count != 0)
        {
            return;
        }

        _coefficient /= SqlExactDecimal.Power(_scale);
        _scale = 0;
    }

    /// <summary>Captures the exact state for transient storage.</summary>
    /// <returns>Coefficient, scale and operand count.</returns>
    internal readonly object?[] Save() => [_coefficient, _scale, Count];

    /// <summary>Merges independently accumulated decimal contributions.</summary>
    /// <param name="other">Following segment.</param>
    internal void Merge(SqlExactSum other)
    {
        Combine(other._coefficient, other._scale, false);
        Count += other.Count;
    }

    /// <summary>Combines remaining numeric domains and enforces decimal precision.</summary>
    /// <param name="ordinary">Ordinary decimal subtotal.</param>
    /// <param name="integer">Wide integer subtotal.</param>
    /// <returns>Exact completed sum.</returns>
    internal readonly object Value(decimal ordinary, BigInteger integer)
    {
        var total = Total(ordinary, integer, out var scale);
        return SqlExactDecimal.CheckedBox(total, scale);
    }

    /// <summary>Divides the unbounded total before imposing the storage precision of a sum.</summary>
    /// <param name="ordinary">Ordinary decimal subtotal.</param>
    /// <param name="integer">Wide integer subtotal.</param>
    /// <param name="count">Non-null inputs.</param>
    /// <returns>Floating average.</returns>
    internal readonly double Average(decimal ordinary, BigInteger integer, long count)
    {
        var total = Total(ordinary, integer, out var scale);
        return (double)total / (double)(SqlExactDecimal.Power(scale) * count);
    }

    /// <summary>Aligns ordinary and exact subtotals without narrowing.</summary>
    /// <param name="ordinary">Ordinary subtotal.</param>
    /// <param name="integer">Signed wide subtotal.</param>
    /// <param name="common">Combined scale.</param>
    /// <returns>The unbounded coefficient.</returns>
    private readonly BigInteger Total(decimal ordinary, BigInteger integer, out int common)
    {
        var (coefficient, scale) = SqlExactDecimal.Parts(ordinary);
        common = Math.Max(scale, _scale);
        return (_coefficient * SqlExactDecimal.Power(common - _scale))
            + (coefficient * SqlExactDecimal.Power(common - scale))
            + (integer * SqlExactDecimal.Power(common));
    }

    /// <summary>Aligns scales before exact addition or subtraction.</summary>
    /// <param name="coefficient">Operand coefficient.</param>
    /// <param name="scale">Operand scale.</param>
    /// <param name="remove">Whether to subtract.</param>
    private void Combine(BigInteger coefficient, int scale, bool remove)
    {
        var common = Math.Max(_scale, scale);
        _coefficient *= SqlExactDecimal.Power(common - _scale);
        coefficient *= SqlExactDecimal.Power(common - scale);
        _coefficient = remove ? _coefficient - coefficient : _coefficient + coefficient;
        _scale = common;
    }
}
