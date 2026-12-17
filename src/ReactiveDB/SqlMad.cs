// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Retains numeric observations for median absolute deviation.</summary>
internal sealed class SqlMad
{
    /// <summary>Observations reused by successive window frames.</summary>
    private readonly List<object> _values = [];

    /// <summary>Whether the result needs a decimal representation.</summary>
    private bool _decimal;

    /// <summary>Whether the input can exceed decimal range.</summary>
    private bool _floating;

    /// <summary>Accepts a non-null numeric value.</summary>
    /// <param name="value">Observation.</param>
    /// <exception cref="FormatException">Non-numeric observation.</exception>
    internal void Add(object value)
    {
        if (!SqlComparison.IsNumber(value))
        {
            throw new FormatException("MAD requires numeric observations.");
        }

        _decimal |= value is decimal;
        _floating |= value is float or double or Int128;
        _values.Add(value);
    }

    /// <summary>Computes deviations before converting integral results to double precision.</summary>
    /// <returns>Median absolute deviation.</returns>
    internal object Result()
    {
        if (_floating)
        {
            return Measure(SqlWideMath.ToDouble);
        }

        var result = Measure(SqlWideMath.ToDecimal);
        return _decimal ? (object)result : (double)result;
    }

    /// <summary>Finds the middle of a nonempty sample without overflowing a same-sign sum.</summary>
    /// <typeparam name="T">Arithmetic type.</typeparam>
    /// <param name="sample">Mutable sample.</param>
    /// <returns>Continuous median.</returns>
    private static T Median<T>(Span<T> sample)
        where T : struct, INumber<T>
    {
        const int pair = 2;
        sample.Sort();
        var left = sample[(sample.Length - 1) / pair];
        var right = sample[sample.Length / pair];
        var two = T.One + T.One;
        return left < T.Zero && right > T.Zero ? (left + right) / two : left + ((right - left) / two);
    }

    /// <summary>Reuses the sorted sample buffer for absolute distances.</summary>
    /// <typeparam name="T">Arithmetic type.</typeparam>
    /// <param name="convert">Observation converter.</param>
    /// <returns>Median absolute deviation.</returns>
    private T Measure<T>(Func<object, T> convert)
        where T : struct, INumber<T>
    {
        var buffer = ArrayPool<T>.Shared.Rent(_values.Count);
        try
        {
            var sample = buffer.AsSpan(0, _values.Count);
            for (var i = 0; i < sample.Length; i++)
            {
                sample[i] = convert(_values[i]);
            }

            var center = Median(sample);
            foreach (ref var value in sample)
            {
                value = T.Abs(value - center);
            }

            return Median(sample);
        }
        finally
        {
            ArrayPool<T>.Shared.Return(buffer, clearArray: true);
        }
    }
}
