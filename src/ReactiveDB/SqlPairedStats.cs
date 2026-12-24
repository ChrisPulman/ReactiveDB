// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Accumulates paired central moments in a single pass.</summary>
internal sealed class SqlPairedStats
{
    /// <summary>Function names shared with the reduction grammar.</summary>
    internal const string Names = "corr|covar_pop|covar_samp|regr_count|regr_avgx|regr_avgy|regr_sxx|regr_syy|regr_sxy|regr_r2|regr_slope|regr_intercept|weighted_avg|wavg";

    /// <summary>Lookup used once when binding each reduction.</summary>
    private static readonly FrozenSet<string> Operations = Names.Split('|').ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Complete pairs seen by a distinct aggregate.</summary>
    private HashSet<(double X, double Y)>? _seen;

    /// <summary>Number of complete pairs.</summary>
    private long _count;

    /// <summary>Mean of independent values.</summary>
    private double _x;

    /// <summary>Mean of dependent values.</summary>
    private double _y;

    /// <summary>Centered sum of squares for independent values.</summary>
    private double _xx;

    /// <summary>Centered sum of squares for dependent values.</summary>
    private double _yy;

    /// <summary>Centered sum of products.</summary>
    private double _xy;

    /// <summary>Checks whether a reduction takes a pair.</summary>
    /// <param name="operation">Aggregate name.</param>
    /// <returns>Whether to bind a pair.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(string operation) => Operations.Contains(operation);

    /// <summary>Projects a statistic from a shared group or window accumulator.</summary>
    /// <param name="state">Accumulator, or null for no complete pairs.</param>
    /// <param name="operation">Bound statistic.</param>
    /// <returns>Count, statistic or null.</returns>
    internal static object? Read(object? state, string operation)
    {
        if (IsWeighted(operation))
        {
            return ((ISqlWeightedResult?)state)?.Result;
        }

        if (state is IntegerRegression integer)
        {
            return ReadInteger(integer, operation);
        }

        var paired = (SqlPairedStats?)state;
        return operation == "REGR_COUNT" ? (object)checked((uint)(paired?._count ?? 0)) : paired?.Result(operation);
    }

    /// <summary>Identifies weighted averages and their alias.</summary>
    /// <param name="operation">Aggregate name.</param>
    /// <returns>Whether it uses a weighted state.</returns>
    internal static bool IsWeighted(string operation) => operation is "WEIGHTED_AVG" or "WAVG";

    /// <summary>Updates means and second moments for a complete input pair.</summary>
    /// <param name="dependent">Dependent variable.</param>
    /// <param name="independent">Independent variable.</param>
    /// <param name="distinct">Whether to reject duplicate pairs.</param>
    /// <param name="budget">Shared distinct pair counter.</param>
    internal void Add(object dependent, object independent, bool distinct, SqlReductionBudget? budget = null)
    {
        var x = Convert.ToDouble(independent, CultureInfo.InvariantCulture);
        var y = Convert.ToDouble(dependent, CultureInfo.InvariantCulture);
        if (distinct && !SqlReductionBudget.Add(_seen ??= [], (x, y), budget))
        {
            return;
        }

        _count++;
        var dx = x - _x;
        var dy = y - _y;
        _x += dx / _count;
        _y += dy / _count;
        _xx += dx * (x - _x);
        _yy += dy * (y - _y);
        _xy += dx * (y - _y);
    }

    /// <summary>Projects an exact integer pair accumulator with SQL aggregate semantics.</summary>
    /// <param name="state">Integer pair statistics.</param>
    /// <param name="operation">Bound statistic.</param>
    /// <returns>Count, statistic or null.</returns>
    private static object? ReadInteger(in IntegerRegression state, string operation)
    {
        if (operation == "REGR_COUNT")
        {
            return checked((uint)state.Count);
        }

        return state.Count == 0 ? null : operation switch
        {
            "COVAR_POP" => state.PopulationCovariance,
            "COVAR_SAMP" => state.SampleCovariance,
            "REGR_AVGX" => state.X.Mean,
            "REGR_AVGY" => state.Y.Mean,
            "REGR_SXX" => state.X.CenteredSquares,
            "REGR_SYY" => state.Y.CenteredSquares,
            _ => IntegerCoefficient(state, operation),
        };
    }

    /// <summary>Projects regression coefficients with SQL constant-input behavior.</summary>
    /// <param name="state">Nonempty integer pair statistics.</param>
    /// <param name="operation">Bound statistic.</param>
    /// <returns>Coefficient or null when undefined.</returns>
    private static double? IntegerCoefficient(in IntegerRegression state, string operation) => operation switch
    {
        "REGR_SXY" => state.CenteredProduct,
        "CORR" => state.Correlation ?? double.NaN,
        "REGR_SLOPE" => state.Slope ?? double.NaN,
        "REGR_R2" => state.RSquared,
        _ => state.Intercept,
    };

    /// <summary>Evaluates a nonempty sample.</summary>
    /// <param name="operation">Bound statistic.</param>
    /// <returns>Statistic or null for an undefined sample.</returns>
    private double? Result(string operation) => operation == "REGR_SXY" ? _xy : operation switch
    {
        "COVAR_POP" => _xy / _count,
        "COVAR_SAMP" => _count > 1 ? _xy / (_count - 1) : null,
        "REGR_AVGX" => _x,
        "REGR_AVGY" => _y,
        "REGR_SXX" => _xx,
        "REGR_SYY" => _yy,
        _ => Regression(operation),
    };

    /// <summary>Evaluates a correlation or regression coefficient.</summary>
    /// <param name="operation">Coefficient name.</param>
    /// <returns>Requested coefficient.</returns>
    private double? Regression(string operation)
    {
        if (operation == "CORR")
        {
            return _xy / (Math.Sqrt(_xx) * Math.Sqrt(_yy));
        }

        if (_xx == 0)
        {
            return operation == "REGR_SLOPE" ? double.NaN : null;
        }

        if (operation == "REGR_R2")
        {
            if (_yy == 0)
            {
                return 1;
            }

            var correlation = _xy / (Math.Sqrt(_xx) * Math.Sqrt(_yy));
            return correlation * correlation;
        }

        var slope = _xy / _xx;
        return operation == "REGR_SLOPE" ? slope : _y - (slope * _x);
    }
}
