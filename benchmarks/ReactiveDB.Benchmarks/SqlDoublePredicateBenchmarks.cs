// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>DOUBLE filters including values near the SQL decimal comparison boundary.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL DOUBLE comparisons")]
public class SqlDoublePredicateBenchmarks
{
    /// <summary>Period of the ordinary input.</summary>
    private const int Period = 101;

    /// <summary>One binary step above one.</summary>
    private const double Step = 2.220446049250313e-16;

    /// <summary>Compared literal.</summary>
    private readonly SqlDoublePredicateFilter _filter = new(1.0);

    /// <summary>Prepared input.</summary>
    private VectorBatch<double> _batch;

    /// <summary>Selection output.</summary>
    private int[] _selected = [];

    /// <summary>Gets or sets the row count.</summary>
    [Params(2048, 65_536)]
    public int Rows { get; set; }

    /// <summary>Gets or sets a value indicating whether values cluster near the comparison boundary.</summary>
    [Params(false, true)]
    public bool NearBoundary { get; set; }

    /// <summary>Prepares input outside the measured operation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var values = new double[Rows];
        for (var row = 0; row < Rows; row++)
        {
            values[row] = NearBoundary ? 1 + ((row % 3) * Step) : (row % Period) / 8.0;
        }

        _batch = new(VectorColumns.Flat<double>(values, null), null);
        _selected = new int[Rows];
    }

    /// <summary>Evaluates using SQL scalar comparison for each value.</summary>
    /// <returns>Matched rows.</returns>
    [Benchmark(Baseline = true)]
    public int Scalar() => _filter.Filter(_batch, VectorComparison.Greater, VectorExecution.Scalar, _selected, CancellationToken.None);

    /// <summary>Evaluates using vector comparison and boundary correction.</summary>
    /// <returns>Matched rows.</returns>
    [Benchmark]
    public int Vector() => _filter.Filter(_batch, VectorComparison.Greater, VectorExecution.Vector, _selected, CancellationToken.None);
}
