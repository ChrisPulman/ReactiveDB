// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Compensated sums and log-domain geometric means.</summary>
internal sealed class SqlPreciseTotal
{
    /// <summary>Running sum.</summary>
    private double _sum;

    /// <summary>Accumulated rounding correction.</summary>
    private double _correction;

    /// <summary>Recognizes supported aggregate names.</summary>
    /// <param name="name">Normalized name.</param>
    /// <returns>Whether supported.</returns>
    internal static bool Supports(string name) => name is "FSUM" or "SUMKAHAN" or "FAVG" or "GEOMEAN" or "GEOMETRIC_MEAN";

    /// <summary>Adds one non-null value.</summary>
    /// <param name="value">Numeric value.</param>
    /// <param name="operation">Aggregate.</param>
    /// <exception cref="ArgumentOutOfRangeException">Nonpositive geometric input.</exception>
    internal void Add(object value, string operation)
    {
        var number = value is Int128 wide ? (double)wide : Convert.ToDouble(value, CultureInfo.InvariantCulture);
        if (operation is "GEOMEAN" or "GEOMETRIC_MEAN")
        {
            if (number <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Geometric mean requires positive values.");
            }

            number = Math.Log(number);
        }

        var adjusted = number - _correction;
        var next = _sum + adjusted;
        _correction = (next - _sum) - adjusted;
        _sum = next;
    }

    /// <summary>Computes the completed statistic.</summary>
    /// <param name="operation">Aggregate.</param>
    /// <param name="count">Non-null count.</param>
    /// <returns>Statistic.</returns>
    internal double Result(string operation, long count) => operation switch
    {
        "FAVG" => _sum / count,
        "GEOMEAN" or "GEOMETRIC_MEAN" => Math.Exp(_sum / count),
        _ => _sum,
    };
}
