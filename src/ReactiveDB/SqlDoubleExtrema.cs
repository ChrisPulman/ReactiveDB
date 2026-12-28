// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Ordered DOUBLE extrema retaining the first of equal inputs.</summary>
internal record struct SqlDoubleExtrema
{
    /// <summary>First minimum.</summary>
    private double _minimum;

    /// <summary>First maximum.</summary>
    private double _maximum;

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
        if (Count == 0 || DoubleVectorKernel.Order(value, _minimum) < 0)
        {
            _minimum = value;
        }

        if (Count == 0 || DoubleVectorKernel.Order(value, _maximum) > 0)
        {
            _maximum = value;
        }

        Count++;
    }
}
