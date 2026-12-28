// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Bound empirical quantiles with one ordering shared by all requested fractions.</summary>
internal sealed class SqlQuantile
{
    /// <summary>Sampled order statistic.</summary>
    internal const string ReservoirName = "RESERVOIR_QUANTILE";

    /// <summary>Whether to compress observations into centroids.</summary>
    private readonly bool _approximate;

    /// <summary>Maximum retained observations, or zero for an exact quantile.</summary>
    private readonly int _limit;

    /// <summary>Whether to interpolate adjacent values.</summary>
    private readonly bool _continuous;

    /// <summary>Whether positions count from the largest observation.</summary>
    private readonly bool _descending;

    /// <summary>Single requested fraction.</summary>
    private readonly decimal _fraction;

    /// <summary>Requested fractions in output order for a list request.</summary>
    private readonly decimal[]? _many;

    /// <summary>Initializes a new instance of the <see cref="SqlQuantile"/> class.</summary>
    /// <param name="operation">Bound operation.</param>
    /// <param name="parameter">Constant scalar or list of fractions.</param>
    /// <exception cref="FormatException">Mixed directions.</exception>
    internal SqlQuantile(string operation, object? parameter)
    {
        _approximate = operation == SqlDigest.Name;
        _continuous = operation == "QUANTILE_CONT";
        if (parameter is not IList list)
        {
            var fraction = Fraction(parameter);
            _descending = decimal.IsNegative(fraction);
            _fraction = Math.Abs(fraction);
            return;
        }

        var ascending = false;
        _many = new decimal[list.Count];
        for (var i = 0; i < list.Count; i++)
        {
            var value = Fraction(list[i]);
            ascending |= value > 0;
            _descending |= decimal.IsNegative(value);
            _many[i] = Math.Abs(value);
        }

        if (ascending && _descending)
        {
            throw new FormatException("Quantile fractions must have consistent signs.");
        }
    }

    /// <summary>Initializes a new instance of the <see cref="SqlQuantile"/> class for a percentile.</summary>
    /// <param name="operation">Quantile function.</param>
    /// <param name="parameter">Unsigned probability or probability list.</param>
    /// <param name="descending">Direction from the sort clause, including for zero fractions.</param>
    /// <exception cref="FormatException">Negative percentile.</exception>
    internal SqlQuantile(string operation, object? parameter, bool descending)
        : this(operation, parameter)
    {
        if (_descending)
        {
            throw new FormatException("Percentile fractions must be between zero and one.");
        }

        _descending = descending;
    }

    /// <summary>Initializes a new instance of the <see cref="SqlQuantile"/> class for reservoir sampling.</summary>
    /// <param name="parameter">Unsigned quantile fractions.</param>
    /// <param name="limit">Maximum retained observations.</param>
    private SqlQuantile(object? parameter, int limit)
        : this(ReservoirName, parameter, false) => _limit = limit;

    /// <summary>Gets a value indicating whether results lie between two observations.</summary>
    internal bool Interpolates => _continuous;

    /// <summary>Gets the decimal digits that the fractions add to an interpolated observation.</summary>
    internal int Digits
    {
        get
        {
            var digits = (int)_fraction.Scale;
            foreach (var fraction in _many ?? [])
            {
                digits = Math.Max(digits, fraction.Scale);
            }

            return digits;
        }
    }

    /// <summary>Binds optional unsigned fractions and a positive integer sample size.</summary>
    /// <typeparam name="T">Parameter source.</typeparam>
    /// <param name="count">Arguments after the input.</param>
    /// <param name="state">Bound argument source.</param>
    /// <param name="read">Parameter accessor.</param>
    /// <returns>Sampled quantile definition.</returns>
    /// <exception cref="FormatException">Invalid sample size or argument count.</exception>
    internal static SqlQuantile Reservoir<T>(int count, T state, Func<T, int, object?> read)
    {
        const int parameters = 2;
        const int capacity = 8_192;
        const decimal median = 0.5M;
        if (count is < 0 or > parameters)
        {
            throw new FormatException("Expected a value, optional fractions and optional sample size.");
        }

        var size = count == parameters ? read(state, 1) : capacity;
        if (!SqlComparison.IsNumber(size) || SqlWideMath.ToDouble(size) is not (>= 1 and <= int.MaxValue))
        {
            throw new FormatException("Expected a positive sample size.");
        }

        var limit = SqlWideMath.ToDecimal(size);
        return decimal.IsInteger(limit) ? new SqlQuantile(count == 0 ? median : read(state, 0), (int)limit) : throw new FormatException("Expected an integer sample size.");
    }

    /// <summary>Recognizes quantile reductions.</summary>
    /// <param name="operation">Normalized aggregate name.</param>
    /// <returns>Whether to bind fractions.</returns>
    internal static bool Supports(string operation) => operation is SqlDigest.Name or ReservoirName or "QUANTILE" or "QUANTILE_DISC" or "QUANTILE_CONT";

    /// <summary>Evaluates fractions without any input row bindings.</summary>
    /// <param name="operation">Normalized aggregate name.</param>
    /// <param name="argument">Arguments, reduced to the input expression on return.</param>
    /// <returns>Bound quantile or null for a different reduction.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static SqlQuantile? Bind(string operation, ref string argument)
    {
        if (!Supports(operation))
        {
            return null;
        }

        var parts = SqlGrammar.Split(argument);
        if (operation == ReservoirName)
        {
            argument = parts[0];
            return Reservoir(parts.Length - 1, parts, static (items, index) => new SqlExpression<int>(items[index + 1], [], predicate: true).Bind()(0));
        }

        if (parts.Length != 2)
        {
            throw new FormatException("Quantiles require a value and a constant fraction.");
        }

        argument = parts[0];
        var read = new SqlExpression<int>(parts[1], [], predicate: true).Bind();
        return new(operation, read(0));
    }

    /// <summary>Resolves a single result or a list with one result per fraction.</summary>
    /// <param name="type">Declaration of one result.</param>
    /// <returns>Result declaration.</returns>
    internal string Declare(string type) => _many is null ? type : $"{type}[]";

    /// <summary>Tests whether a newly accepted value grows the sample.</summary>
    /// <param name="count">Number of accepted values including this one.</param>
    /// <returns>True for exact samples and unfilled reservoirs.</returns>
    internal bool Retains(long count) => _limit == 0 || count <= _limit;

    /// <summary>Creates independent state for a group, list or window.</summary>
    /// <param name="capacity">Known input size or zero.</param>
    /// <returns>Empty observation buffer.</returns>
    internal Sample CreateSample(int capacity) => new(_limit == 0 ? capacity : Math.Min(capacity, _limit), _limit);

    /// <summary>Reduces an existing list without reordering the source.</summary>
    /// <param name="values">List cells.</param>
    /// <returns>Scalar or list result, or null when no observation exists.</returns>
    internal object? Reduce(IList values)
    {
        if (_approximate)
        {
            var digest = new SqlDigest();
            foreach (var observation in values)
            {
                if (observation is not null)
                {
                    digest.Add(observation);
                }
            }

            return Estimate(digest);
        }

        var sample = CreateSample(values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] is { } value)
            {
                sample.Add(value);
            }
        }

        return sample.Count == 0 ? null : Result(sample);
    }

    /// <summary>Reads all probabilities from the same compressed distribution.</summary>
    /// <param name="digest">Accumulated observations.</param>
    /// <returns>Estimates or null for no finite input.</returns>
    internal object? Estimate(SqlDigest digest) => digest.HasValues ? Evaluate(digest, 0) : null;

    /// <summary>Evaluates a nonempty group or window.</summary>
    /// <param name="sample">Non-null observations.</param>
    /// <returns>Requested order statistics.</returns>
    internal object Result(Sample sample)
    {
        sample.Order();
        return Evaluate(sample, sample.Count);
    }

    /// <summary>Computes positions directly without iterating a generated progression.</summary>
    /// <param name="start">First term.</param>
    /// <param name="step">Signed increment.</param>
    /// <param name="count">Number of terms.</param>
    /// <returns>Requested order statistics.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object Series(long start, long step, decimal count) => Evaluate(new Progression(start, step, count), count);

    /// <summary>Interpolates numeric values and temporal ticks.</summary>
    /// <param name="left">Lower cell.</param>
    /// <param name="right">Higher cell.</param>
    /// <param name="weight">Fractional offset.</param>
    /// <returns>Interpolated value.</returns>
    /// <exception cref="FormatException">Unsupported continuous input type.</exception>
    private static object Interpolate(object left, object right, decimal weight)
    {
        return left switch
        {
            _ when left is ExactDecimal || right is ExactDecimal => SqlDecimalMiddle.Between(left, right, weight),
            decimal number => (number * (1 - weight)) + (SqlWideMath.ToDecimal(right) * weight),
            DateOnly day => Timestamp(day.ToDateTime(TimeOnly.MinValue), ((DateOnly)right).ToDateTime(TimeOnly.MinValue), weight),
            DateTime stamp => Timestamp(stamp, (DateTime)right, weight),
            DateTimeOffset instant => new DateTimeOffset(Timestamp(instant.UtcDateTime, ((DateTimeOffset)right).UtcDateTime, weight)),
            TimeOnly time => time.Add(TimeSpan.FromTicks((long)((((TimeOnly)right).Ticks - time.Ticks) * weight))),
            _ when SqlComparison.IsNumber(left) => (SqlWideMath.ToDouble(left) * SqlRealNumber.FromDecimal(1 - weight))
                + (SqlWideMath.ToDouble(right) * SqlRealNumber.FromDecimal(weight)),
            _ => throw new FormatException("Continuous quantiles require numeric or temporal values."),
        };

        static DateTime Timestamp(DateTime a, DateTime b, decimal part) => a.AddTicks((long)((b.Ticks - a.Ticks) * part));
    }

    /// <summary>Validates a signed probability.</summary>
    /// <param name="value">Fraction.</param>
    /// <returns>Decimal probability.</returns>
    /// <exception cref="FormatException">Non-numeric or out-of-range probability.</exception>
    private decimal Fraction(object? value)
    {
        if (!SqlComparison.IsNumber(value) || Math.Abs(SqlWideMath.ToDouble(value)) is not <= 1)
        {
            throw new FormatException("Expected a quantile fraction between -1 and 1.");
        }

        var fraction = SqlWideMath.ToDecimal(value);
        if (_approximate && fraction < 0)
        {
            throw new FormatException("Approximate quantile fractions must be between zero and one.");
        }

        return Math.Abs(fraction) > 1 ? throw new FormatException("Quantile exceeds one.") : fraction;
    }

    /// <summary>Preserves the order and multiplicity of requested quantiles.</summary>
    /// <typeparam name="T">Indexed input.</typeparam>
    /// <param name="values">Ordered observations.</param>
    /// <param name="count">Number of observations.</param>
    /// <returns>Selected value or list.</returns>
    private object Evaluate<T>(T values, decimal count)
        where T : IQuantileInput
    {
        if (_many is null)
        {
            return Select(values, count, _fraction);
        }

        var result = new object[_many.Length];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = Select(values, count, _many[i]);
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Uses the inverse empirical distribution or linear interpolation.</summary>
    /// <typeparam name="T">Indexed input.</typeparam>
    /// <param name="values">Ordered observations.</param>
    /// <param name="count">Number of observations.</param>
    /// <param name="fraction">Magnitude of the requested probability.</param>
    /// <returns>Selected or interpolated value.</returns>
    private object Select<T>(T values, decimal count, decimal fraction)
        where T : IQuantileInput
    {
        if (_approximate)
        {
            return values.At(fraction);
        }

        var last = count - 1;
        if (_limit != 0)
        {
            return values.At(Math.Floor(last * fraction));
        }

        if (!_continuous)
        {
            var index = Math.Max(0, Math.Ceiling(count * fraction) - 1);
            return values.At(_descending ? last - index : index);
        }

        var rank = last * (_descending ? 1 - fraction : fraction);
        var lower = Math.Floor(rank);
        return Interpolate(values.At(lower), values.At(Math.Ceiling(rank)), rank - lower);
    }

    /// <summary>Ascending view of a generated progression.</summary>
    /// <param name="start">First generated value.</param>
    /// <param name="step">Signed stride.</param>
    /// <param name="count">Number of terms.</param>
    private readonly struct Progression(long start, long step, decimal count) : IQuantileInput
    {
        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public object At(decimal index) => (long)(start + ((step < 0 ? count - 1 - index : index) * step));
    }

    /// <summary>Mutable observations private to one aggregate state.</summary>
    /// <param name="capacity">Known list size, or zero when scanning a stream.</param>
    /// <param name="limit">Reservoir size or zero for exact results.</param>
    internal sealed class Sample(int capacity, int limit) : IQuantileInput
    {
        /// <summary>Non-null cells.</summary>
        private readonly List<object> _cells =
#if NET11_0_OR_GREATER
            [with(capacity)];
#else
            new(capacity);
#endif

        /// <summary>Number of observations considered for sampling.</summary>
        private long _seen;

        /// <summary>Independent reservoir draws.</summary>
        private SqlSampleRandom _random;

        /// <summary>Whether appended cells still form a sorted run.</summary>
        private bool _ordered = true;

        /// <summary>Gets the number of observations.</summary>
        internal int Count => _cells.Count;

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public object At(decimal index) => _cells[(int)index];

        /// <summary>Appends one input value.</summary>
        /// <param name="value">Non-null cell.</param>
        internal void Add(object value)
        {
            if (limit != 0 && Sampled(value))
            {
                return;
            }

            if (_ordered && _cells.Count != 0 && SqlComparison.Compare(_cells[^1], value) > 0)
            {
                _ordered = false;
            }

            _cells.Add(value);
        }

        /// <summary>Orders all observations for rank queries.</summary>
        internal void Order()
        {
            if (!_ordered)
            {
                _cells.Sort(SqlComparison.Values);
            }

            _ordered = true;
        }

        /// <summary>Replaces a retained value with probability limit divided by the stream length.</summary>
        /// <param name="value">Candidate observation.</param>
        /// <returns>Whether the reservoir is full and the candidate has been processed.</returns>
        /// <exception cref="FormatException">Non-numeric observation.</exception>
        private bool Sampled(object value)
        {
            if (!SqlComparison.IsNumber(value))
            {
                throw new FormatException("Reservoir quantiles require numeric observations.");
            }

            if (_seen == limit)
            {
                _random = new(null);
            }

            _seen++;
            if (_seen <= limit)
            {
                return false;
            }

            _random.Replace(_cells, value, _seen);
            _ordered = false;
            return true;
        }
    }
}
