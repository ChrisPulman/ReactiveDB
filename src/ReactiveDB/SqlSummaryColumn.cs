// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates bounded, single-pass statistics for one summarized column.</summary>
/// <param name="name">Output column name.</param>
/// <param name="declaration">Known SQL type declaration.</param>
internal sealed class SqlSummaryColumn(string name, string? declaration)
{
    /// <summary>Fractional digits in a null percentage.</summary>
    private const int Scale = 2;

    /// <summary>Distinct value estimator.</summary>
    private readonly SqlApproxDistinct _distinct = new();

    /// <summary>Bounded quantile estimator.</summary>
    private readonly SqlDigest _digest = new();

    /// <summary>Observed SQL type.</summary>
    private SqlInferredType _inferred;

    /// <summary>Smallest non-null input.</summary>
    private object? _minimum;

    /// <summary>Largest non-null input.</summary>
    private object? _maximum;

    /// <summary>Number of non-null observations.</summary>
    private long _count;

    /// <summary>Number of finite statistical observations.</summary>
    private long _finite;

    /// <summary>Running coordinate mean.</summary>
    private double _mean;

    /// <summary>Sum of squared deviations from the mean.</summary>
    private double _squares;

    /// <summary>Accepts a single column value.</summary>
    /// <param name="value">SQL scalar or null.</param>
    internal void Add(object? value)
    {
        if (value is null)
        {
            return;
        }

        if (declaration is null)
        {
            _inferred.Observe(value, 0);
        }

        _count++;
        _distinct.Add(value);
        if (_minimum is null || SqlComparison.Compare(value, _minimum) < 0)
        {
            _minimum = value;
        }

        if (_maximum is null || SqlComparison.Compare(value, _maximum) > 0)
        {
            _maximum = value;
        }

        Observe(value);
    }

    /// <summary>Produces the SQL SUMMARIZE output row.</summary>
    /// <param name="total">Total input row count.</param>
    /// <returns>Column metadata and statistics.</returns>
    internal object?[] Result(long total)
    {
        const decimal lower = 0.25M;
        const decimal median = 0.5M;
        const decimal upper = 0.75M;
        const decimal percent = 100M;
        return
        [
            name, SqlTypeInfo.Describe(declaration ?? _inferred.Declaration()).Name, Text(_minimum), Text(_maximum),
            _distinct.Result(), Average(),
            _finite > 1 && SqlComparison.IsNumber(_minimum) ? Text(Math.Sqrt(Math.Max(0, _squares / (_finite - 1)))) : null,
            Quartile(lower), Quartile(median), Quartile(upper), total,
            total == 0 ? null : Math.Round(percent * (total - _count) / total, Scale, MidpointRounding.AwayFromZero),
        ];
    }

    /// <summary>Formats an optional value in invariant SQL notation.</summary>
    /// <param name="value">Value to format.</param>
    /// <returns>SQL text or null.</returns>
    private static string? Text(object? value) => value is null ? null : SqlTemporal.Format(value);

    /// <summary>Accumulates a finite numeric or temporal coordinate.</summary>
    /// <param name="value">Current observation.</param>
    private void Observe(object value)
    {
        if (!SqlComparison.IsNumber(value) && value is not DateOnly and not DateTime and not TimeOnly)
        {
            return;
        }

        _digest.Add(value);
        var coordinate = value switch
        {
            DateOnly date => (double)date.DayNumber * TimeSpan.TicksPerDay,
            DateTime stamp => stamp.Ticks,
            TimeOnly time => time.Ticks,
            _ => SqlWideMath.ToDouble(value),
        };
        if (!double.IsFinite(coordinate))
        {
            return;
        }

        _finite++;
        var delta = coordinate - _mean;
        _mean += delta / _finite;
        _squares += delta * (coordinate - _mean);
    }

    /// <summary>Restores temporal means while retaining fractional numeric means.</summary>
    /// <returns>Formatted mean or null.</returns>
    private string? Average() => _finite == 0 ? null : Text(_minimum switch
    {
        DateOnly => new DateTime(Math.Min((long)_mean, DateTime.MaxValue.Ticks), DateTimeKind.Unspecified),
        DateTime stamp => new DateTime(Math.Min((long)_mean, DateTime.MaxValue.Ticks), stamp.Kind),
        TimeOnly => new TimeOnly((long)Math.Clamp(_mean, 0, TimeOnly.MaxValue.Ticks)),
        _ => (object)_mean,
    });

    /// <summary>Formats a requested approximate percentile.</summary>
    /// <param name="fraction">Percentile fraction.</param>
    /// <returns>SQL text or null.</returns>
    private string? Quartile(decimal fraction) => _digest.HasValues ? Text(_digest.At(fraction)) : null;
}
