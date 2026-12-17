// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates central moments using an online recurrence.</summary>
internal sealed class SqlMoments
{
    /// <summary>Sample size threshold.</summary>
    private const int Two = 2;

    /// <summary>Sample size for corrected kurtosis.</summary>
    private const int Four = 4;

    /// <summary>Running mean.</summary>
    private double _mean;

    /// <summary>Sum of squared deviations.</summary>
    private double _second;

    /// <summary>Sum of cubed deviations.</summary>
    private double _third;

    /// <summary>Sum of fourth-power deviations.</summary>
    private double _fourth;

    /// <summary>Recognizes supported higher moments.</summary>
    /// <param name="operation">Uppercase name.</param>
    /// <returns>Whether supported.</returns>
    internal static bool Supports(string operation) => operation is "SKEWNESS" or "KURTOSIS" or "KURTOSIS_POP";

    /// <summary>Evaluates a discrete uniform progression independently of its offset and stride.</summary>
    /// <param name="operation">Normalized function name.</param>
    /// <param name="count">Nonzero cardinality.</param>
    /// <returns>Standardized moment, or null for insufficient observations.</returns>
    internal static double? Series(string operation, double count)
    {
        const double excess = -1.2;
        if (count < Minimum(operation))
        {
            return null;
        }

        var square = count * count;
        return operation switch
        {
            "SKEWNESS" => 0,
            "KURTOSIS" => excess,
            _ => excess * (square + 1) / (square - 1),
        };
    }

    /// <summary>Updates the first four central moments.</summary>
    /// <param name="value">Accepted numeric input.</param>
    /// <param name="count">Count including this input.</param>
    /// <exception cref="FormatException">The input is not numeric.</exception>
    internal void Add(object value, long count)
    {
        if (!SqlComparison.IsNumber(value))
        {
            throw new FormatException("Moment aggregates require numeric values.");
        }

        const int three = 3;
        const int six = 6;
        var n = (double)count;
        var delta = SqlWideMath.ToDouble(value) - _mean;
        var deltaN = delta / n;
        var deltaSquared = deltaN * deltaN;
        var term = delta * deltaN * (n - 1);
        _mean += deltaN;
        _fourth += (term * deltaSquared * ((n * n) - (three * n) + three)) + (six * deltaSquared * _second) - (Four * deltaN * _third);
        _third += (term * deltaN * (n - Two)) - (three * deltaN * _second);
        _second += term;
    }

    /// <summary>Computes unbiased skewness or excess kurtosis.</summary>
    /// <param name="operation">Requested moment.</param>
    /// <param name="count">Number of accepted values.</param>
    /// <returns>Statistic or null when undefined.</returns>
    /// <exception cref="OverflowException">The statistic is nonfinite.</exception>
    internal double? Result(string operation, long count)
    {
        if (count < Minimum(operation) || _second <= 0)
        {
            return null;
        }

        var n = (double)count;
        var value = operation == "SKEWNESS" ? Skew(n) : Kurtosis(n, operation == "KURTOSIS");
        return double.IsFinite(value) ? value : throw new OverflowException("Moment result is not finite.");
    }

    /// <summary>Returns the minimum sample size for a statistic.</summary>
    /// <param name="operation">Normalized aggregate name.</param>
    /// <returns>Required count.</returns>
    private static int Minimum(string operation)
    {
        const int three = 3;
        return operation switch { "SKEWNESS" => three, "KURTOSIS" => Four, _ => Two };
    }

    /// <summary>Applies the sample skewness correction.</summary>
    /// <param name="n">Sample size.</param>
    /// <returns>Corrected skewness.</returns>
    private double Skew(double n) => (Math.Sqrt(n * (n - 1)) / (n - Two)) * Math.Sqrt(n) * (_third / _second) / Math.Sqrt(_second);

    /// <summary>Computes population or sample excess kurtosis.</summary>
    /// <param name="n">Sample size.</param>
    /// <param name="sample">Whether to correct sample bias.</param>
    /// <returns>Excess kurtosis.</returns>
    private double Kurtosis(double n, bool sample)
    {
        const int three = 3;
        var ratio = n * (_fourth / _second) / _second;
        return sample ? (n - 1) * (((n + 1) * ratio) - (three * (n - 1))) / ((n - Two) * (n - three)) : ratio - three;
    }
}
