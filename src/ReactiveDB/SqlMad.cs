// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains numeric observations for median absolute deviation.</summary>
internal sealed class SqlMad
{
    /// <summary>Numeric observations.</summary>
    private readonly List<object> _values = [];

    /// <summary>Central value accumulator.</summary>
    private readonly SqlMedian _median = new();

    /// <summary>Accepts a non-null numeric value.</summary>
    /// <param name="value">Observation.</param>
    /// <exception cref="FormatException">Non-numeric observation.</exception>
    internal void Add(object value)
    {
        if (!SqlComparison.IsNumber(value))
        {
            throw new FormatException("MAD requires numeric observations.");
        }

        _values.Add(value);
        _median.Add(value);
    }

    /// <summary>Computes the median of distances from the original median.</summary>
    /// <returns>Median absolute deviation.</returns>
    internal object Result()
    {
        var center = _median.Result();
        var deviations = new SqlMedian();
        foreach (var value in _values)
        {
            deviations.Add(value is decimal number
                ? (object)Math.Abs(number - SqlWideMath.ToDecimal(center))
                : Math.Abs(SqlWideMath.ToDouble(value) - SqlWideMath.ToDouble(center)));
        }

        return deviations.Result();
    }
}
