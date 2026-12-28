// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Maintains a lower max heap and an upper min heap for running medians.</summary>
internal sealed class SqlMedian
{
    /// <summary>Divisor for a pair of central elements.</summary>
    private const int Pair = 2;

    /// <summary>Lower half, including the middle element for an odd count.</summary>
    private readonly PriorityQueue<object, object> _lower = new(Comparer<object>.Create(static (a, b) => SqlComparison.Compare(b, a)));

    /// <summary>Upper half.</summary>
    private readonly PriorityQueue<object, object> _upper = new(Comparer<object>.Create(SqlComparison.Compare));

    /// <summary>Inserts a non-null cell, restoring the size invariant.</summary>
    /// <param name="value">Accepted input.</param>
    internal void Add(object value)
    {
        if (_lower.Count == _upper.Count)
        {
            var next = _upper.EnqueueDequeue(value, value);
            _lower.Enqueue(next, next);
        }
        else
        {
            var next = _lower.EnqueueDequeue(value, value);
            _upper.Enqueue(next, next);
        }
    }

    /// <summary>Reads the central value or interpolates the middle pair.</summary>
    /// <returns>Continuous numeric or temporal median, or the lower discrete median.</returns>
    internal object Result()
    {
        const decimal half = 0.5M;
        var left = _lower.Peek();
        var right = _lower.Count == _upper.Count ? _upper.Peek() : left;
        return left switch
        {
            _ when left is ExactDecimal || right is ExactDecimal => SqlDecimalMiddle.Between(left, right, half),
            _ when left is Int128 or UInt128 or BigInteger || right is Int128 or UInt128 or BigInteger => (SqlWideMath.ToDouble(left) + SqlWideMath.ToDouble(right)) / Pair,
            double or float => (SqlWideMath.ToDouble(left) / Pair) + (SqlWideMath.ToDouble(right) / Pair),
            decimal number => DecimalMiddle(number, SqlWideMath.ToDecimal(right)),
            DateOnly day => Middle(day.ToDateTime(TimeOnly.MinValue), ((DateOnly)right).ToDateTime(TimeOnly.MinValue)),
            DateTime stamp => Middle(stamp, (DateTime)right),
            DateTimeOffset instant => new DateTimeOffset(Middle(instant.UtcDateTime, ((DateTimeOffset)right).UtcDateTime)),
            TimeOnly time => new TimeOnly(time.Ticks + ((((TimeOnly)right).Ticks - time.Ticks) / Pair)),
            _ when SqlComparison.IsNumber(left) => (double)DecimalMiddle(SqlWideMath.ToDecimal(left), SqlWideMath.ToDecimal(right)),
            _ => left,
        };

        static DateTime Middle(DateTime a, DateTime b) => a.AddTicks((b.Ticks - a.Ticks) / Pair);

        static decimal DecimalMiddle(decimal a, decimal b) => a < 0 && b > 0 ? (a + b) / Pair : a + ((b - a) / Pair);
    }
}
