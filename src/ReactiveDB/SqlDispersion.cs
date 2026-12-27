// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Accumulates a second central moment without storing input rows.</summary>
internal sealed class SqlDispersion
{
    /// <summary>Running mean of accepted values.</summary>
    private double _mean;

    /// <summary>Sum of squared deviations from the running mean.</summary>
    private double _squares;

    /// <summary>Exact origin for wide integer observations, when present.</summary>
    private BigInteger? _origin;

    /// <summary>Recognizes normalized dispersion operations.</summary>
    /// <param name="operation">Uppercase aggregate name.</param>
    /// <returns>Whether to use a second moment.</returns>
    internal static bool Supports(string operation) =>
        operation is "VAR_POP" or "VARIANCE_POP" or "VAR_SAMP" or "VAR_SAMPLE" or "VARIANCE" or "STDDEV_POP" or "STDDEV_SAMP" or "STDDEV" or "SEM";

    /// <summary>Evaluates the second moment of a nonempty arithmetic progression.</summary>
    /// <param name="operation">Requested statistic.</param>
    /// <param name="count">Number of terms.</param>
    /// <param name="step">Signed step.</param>
    /// <returns>Statistic, or null for an insufficient sample.</returns>
    internal static double? Series(string operation, double count, double step)
    {
        const int factor = 12;
        var squares = step * step * count * (count - 1) * (count + 1) / factor;
        return Finish(operation, count, squares);
    }

    /// <summary>Normalizes a second moment using population or sample size.</summary>
    /// <param name="operation">Aggregate name.</param>
    /// <param name="count">Non-null input count.</param>
    /// <param name="squares">Sum of squared deviations.</param>
    /// <returns>Statistic, or null for a single-element sample.</returns>
    internal static double? Finish(string operation, double count, double squares)
    {
        var divisor = operation.EndsWith("_POP", StringComparison.Ordinal) ? count : count - 1;
        if (divisor == 0)
        {
            return null;
        }

        var variance = squares / divisor;
        if (operation == "SEM")
        {
            return Math.Sqrt(variance) / Math.Sqrt(count);
        }

        return operation.StartsWith("STDDEV", StringComparison.Ordinal) ? Math.Sqrt(variance) : variance;
    }

    /// <summary>Restores moments captured by <see cref="Save"/>.</summary>
    /// <param name="cells">Captured cells.</param>
    /// <returns>Equivalent accumulator.</returns>
    internal static SqlDispersion Load(object?[] cells) => new() { _mean = (double)cells[0]!, _squares = (double)cells[1]!, _origin = (BigInteger?)cells[2] };

    /// <summary>Captures the running moments without finishing them.</summary>
    /// <returns>Mean, squared deviations and optional integer origin.</returns>
    internal object?[] Save() => [_mean, _squares, _origin];

    /// <summary>Updates the mean and sum of squared deviations using Welford's recurrence.</summary>
    /// <param name="value">Non-null numeric value.</param>
    /// <param name="count">Count including this value.</param>
    internal void Add(object value, long count)
    {
        const long threshold = 1L << 52;
        if (_origin is null && value is BigInteger or UInt128 or Int128 or >= threshold or <= -threshold or >= (ulong)threshold)
        {
            _origin = SqlBigNumber.Integer(value);
            if (count > 1)
            {
                _mean -= (double)_origin.Value;
            }
        }

        var number = Offset(value);
        var delta = number - _mean;
        _mean += delta / count;
        _squares += delta * (number - _mean);
    }

    /// <summary>Returns the requested dispersion statistic.</summary>
    /// <param name="operation">Aggregate name.</param>
    /// <param name="count">Number of accepted values.</param>
    /// <returns>Variance, standard deviation or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal double? Result(string operation, long count) => Finish(operation, count, _squares);

    /// <summary>Converts integral offsets exactly before projecting them to floating point.</summary>
    /// <param name="value">Non-null numeric observation.</param>
    /// <returns>Observation relative to the wide integer origin, if any.</returns>
    private double Offset(object value)
    {
        if (_origin is not { } origin)
        {
            return SqlWideMath.ToDouble(value);
        }

        return value is float or double or decimal or ExactDecimal
            ? SqlWideMath.ToDouble(value) - (double)origin
            : (double)(SqlBigNumber.Integer(value) - origin);
    }
}
