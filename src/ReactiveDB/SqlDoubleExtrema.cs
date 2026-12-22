// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Ordered DOUBLE extrema retaining the first input in the SQL decimal equality domain.</summary>
internal record struct SqlDoubleExtrema
{
    /// <summary>First minimum.</summary>
    private double _minimum;

    /// <summary>First maximum.</summary>
    private double _maximum;

    /// <summary>Decimal key of the minimum when in range.</summary>
    private decimal _minimumKey;

    /// <summary>Decimal key of the maximum when in range.</summary>
    private decimal _maximumKey;

    /// <summary>Gets the number of non-null inputs.</summary>
    internal long Count { get; private set; }

    /// <summary>Gets the first minimum or null.</summary>
    internal readonly double? Minimum => Count == 0 ? null : _minimum;

    /// <summary>Gets the first maximum or null.</summary>
    internal readonly double? Maximum => Count == 0 ? null : _maximum;

    /// <summary>Consumes a selected batch in logical input order.</summary>
    /// <param name="batch">DOUBLE inputs and validity.</param>
    /// <param name="token">Cancellation between chunks.</param>
    internal void Add(in VectorBatch<double> batch, CancellationToken token)
    {
        for (var row = 0; row < batch.Count; row++)
        {
            VectorOperators.CheckChunk(row, token);
            if (batch.TryRead(row, out var value))
            {
                Add(value);
            }
        }
    }

    /// <summary>Accumulates an input without boxing or narrowing its returned representation.</summary>
    /// <param name="value">Non-null input.</param>
    internal void Add(double value)
    {
        var key = InRange(value) ? (decimal)value : 0M;
        if (Count == 0 || Compare(value, key, _minimum, _minimumKey) < 0)
        {
            (_minimum, _minimumKey) = (value, key);
        }

        if (Count == 0 || Compare(value, key, _maximum, _maximumKey) > 0)
        {
            (_maximum, _maximumKey) = (value, key);
        }

        Count++;
    }

    /// <summary>Detects values in SQL's decimal comparison domain.</summary>
    /// <param name="value">Input.</param>
    /// <returns>Whether decimal normalization is valid.</returns>
    private static bool InRange(double value) => value > (double)decimal.MinValue && value < (double)decimal.MaxValue && !SqlNumericKeys.Tiny(value);

    /// <summary>Compares normalized finite keys or extended floating values.</summary>
    /// <param name="value">New input.</param>
    /// <param name="key">Normalized decimal key of the new input.</param>
    /// <param name="extreme">Current extreme.</param>
    /// <param name="extremeKey">Cached decimal key of the selected extreme.</param>
    /// <returns>SQL order.</returns>
    private static int Compare(double value, decimal key, double extreme, decimal extremeKey) =>
        InRange(value) && InRange(extreme) ? key.CompareTo(extremeKey) : DoubleVectorKernel.Order(value, extreme);
}
