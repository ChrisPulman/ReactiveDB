// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates a weighted mean with compensated sums.</summary>
internal sealed class SqlWeightedAverage : ISqlWeightedResult
{
    /// <summary>Pairs already seen by a distinct aggregate.</summary>
    private HashSet<SqlReductionPair>? _seen;

    /// <summary>Weighted numerator.</summary>
    private double _numerator;

    /// <summary>Numerator compensation.</summary>
    private double _numeratorError;

    /// <summary>Weight denominator.</summary>
    private double _weight;

    /// <summary>Weight compensation.</summary>
    private double _weightError;

    /// <summary>Gets the weighted average, including IEEE zero-denominator results.</summary>
    internal double Result => (_numerator + _numeratorError) / (_weight + _weightError);

    /// <inheritdoc/>
    double ISqlWeightedResult.Result => Result;

    /// <summary>Adds a complete pair to both sums.</summary>
    /// <param name="value">Value to average.</param>
    /// <param name="weight">Corresponding weight.</param>
    /// <param name="distinct">Whether to reject duplicate pairs.</param>
    /// <param name="budget">Shared distinct pair counter.</param>
    /// <exception cref="FormatException">A value is not numeric.</exception>
    internal void Add(object value, object weight, bool distinct, SqlReductionBudget? budget = null)
    {
        var number = Number(value);
        var factor = Number(weight);
        if (distinct && !SqlReductionBudget.Add(_seen ??= [], new(value, weight), budget))
        {
            return;
        }

        AddPair(number, factor);
    }

    /// <summary>Adds an already validated pair in scan order without boxing either input.</summary>
    /// <param name="number">Numeric value.</param>
    /// <param name="factor">Corresponding weight.</param>
    internal void AddPair(double number, double factor)
    {
        Accumulate(ref _numerator, ref _numeratorError, number * factor);
        Accumulate(ref _weight, ref _weightError, factor);
    }

    /// <summary>Reads numeric inputs, including full-width integers.</summary>
    /// <param name="value">Input value.</param>
    /// <returns>Double approximation.</returns>
    /// <exception cref="FormatException">The value is not numeric.</exception>
    private static double Number(object value)
    {
        if (!SqlComparison.IsNumber(value))
        {
            throw new FormatException("Weighted averages require numeric values.");
        }

        return SqlWideMath.ToDouble(value);
    }

    /// <summary>Adds a term using compensated summation for finite values.</summary>
    /// <param name="sum">Running sum.</param>
    /// <param name="error">Compensation.</param>
    /// <param name="value">Next term.</param>
    private static void Accumulate(ref double sum, ref double error, double value)
    {
        var next = sum + value;
        if (!double.IsFinite(sum) || !double.IsFinite(value) || !double.IsFinite(next))
        {
            sum = next;
            error = 0;
            return;
        }

        error += Math.Abs(sum) >= Math.Abs(value) ? (sum - next) + value : (value - next) + sum;
        sum = next;
    }
}
