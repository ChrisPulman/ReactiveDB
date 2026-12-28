// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Retains numeric or temporal observations for median absolute deviation.</summary>
internal sealed class SqlMad
{
    /// <summary>Observations reused by successive window frames.</summary>
    private readonly List<object> _values = [];

    /// <summary>Whether the result needs a decimal representation.</summary>
    private bool _decimal;

    /// <summary>Whether the input can exceed decimal range.</summary>
    private bool _floating;

    /// <summary>Whether an observation needs more digits than a CLR decimal has.</summary>
    private bool _exact;

    /// <summary>Distinguishes calendar dates and timestamps from times of day and numbers.</summary>
    private Type? _temporal;

    /// <summary>Accepts a non-null numeric or temporal value.</summary>
    /// <param name="value">Observation.</param>
    /// <exception cref="FormatException">Unsupported or incompatible observations.</exception>
    internal void Add(object value)
    {
        if (!SqlComparison.IsNumber(value) || _temporal is not null)
        {
            CheckTemporal(value);
        }

        _decimal |= value is decimal;
        _exact |= value is ExactDecimal;
        _floating |= value is float or double or Int128 or UInt128 or BigInteger;
        _values.Add(value);
    }

    /// <summary>Computes deviations before converting integral results to double precision.</summary>
    /// <returns>Median absolute deviation.</returns>
    internal object Result()
    {
        if (_temporal is not null)
        {
            return TemporalDeviation();
        }

        if (_floating)
        {
            return Measure(SqlWideMath.ToDouble);
        }

        if (_exact)
        {
            return SqlDecimalMiddle.Deviation(_values);
        }

        var result = Measure(SqlWideMath.ToDecimal);
        return _decimal ? (object)result : SqlRealNumber.FromDecimal(result);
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

    /// <summary>Checks the temporal domain before accepting a mixed sample.</summary>
    /// <param name="value">Current observation.</param>
    /// <exception cref="FormatException">A clock, calendar or numeric observation was mixed with an incompatible kind.</exception>
    private void CheckTemporal(object value)
    {
        var domain = value switch
        {
            DateOnly or DateTime => typeof(DateTime),
            DateTimeOffset => typeof(DateTimeOffset),
            TimeOnly => typeof(TimeOnly),
            _ => throw new FormatException("MAD expects compatible numeric or temporal observations."),
        };

        if (_values.Count != 0 && domain != _temporal)
        {
            throw new FormatException("MAD cannot mix clock, calendar and numeric observations.");
        }

        _temporal = domain;
    }

    /// <summary>Computes elapsed time without introducing calendar months or local time zone adjustments.</summary>
    /// <returns>Whole days and residual microseconds.</returns>
    private Interval TemporalDeviation()
    {
        const long perDay = TimeSpan.TicksPerDay / TimeSpan.TicksPerMicrosecond;
        var ticks = Measure<decimal>(static value => value switch
        {
            DateOnly date => date.ToDateTime(TimeOnly.MinValue).Ticks,
            DateTime instant => instant.Ticks,
            DateTimeOffset instant => instant.UtcTicks,
            _ => ((TimeOnly)value).Ticks,
        });
        var micros = (long)decimal.Round(ticks / TimeSpan.TicksPerMicrosecond, MidpointRounding.AwayFromZero);
        return new(0, (int)(micros / perDay), micros % perDay);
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
