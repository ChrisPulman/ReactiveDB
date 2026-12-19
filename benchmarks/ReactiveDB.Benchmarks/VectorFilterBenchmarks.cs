// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares the scalar reference and vectorized comparison filters over prepared batches.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Vector filters")]
public class VectorFilterBenchmarks
{
    /// <summary>Integer constant selecting about half of the rows.</summary>
    private const long IntegerThreshold = 8;

    /// <summary>Double constant selecting about half of the rows.</summary>
    private const double DoubleThreshold = 2;

    /// <summary>Integer input.</summary>
    private VectorBatch<long> _integers;

    /// <summary>Double input.</summary>
    private VectorBatch<double> _doubles;

    /// <summary>Selected physical indices.</summary>
    private int[] _destination = [];

    /// <summary>Gets or sets the number of physical rows.</summary>
    [Params(2048, 65_536)]
    public int Rows { get; set; }

    /// <summary>Gets or sets the input shape.</summary>
    [Params(VectorBenchmarkInputs.Flat, VectorBenchmarkInputs.Masked, VectorBenchmarkInputs.Dictionary, VectorBenchmarkInputs.Selection, VectorBenchmarkInputs.Constant)]
    public string Shape { get; set; } = VectorBenchmarkInputs.Flat;

    /// <summary>Creates the inputs.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _integers = VectorBenchmarkInputs.Integers(Shape, Rows);
        _doubles = VectorBenchmarkInputs.Doubles(Shape, Rows);
        _destination = new int[Math.Max(_integers.Count, _doubles.Count)];
    }

    /// <summary>Filters integers one logical row at a time.</summary>
    /// <returns>Selected rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int IntegerScalar() =>
        VectorOperators.Filter<long, Int64VectorKernel>(_integers, VectorComparison.Less, IntegerThreshold, VectorExecution.Scalar, _destination, CancellationToken.None);

    /// <summary>Filters integers with the vector kernels.</summary>
    /// <returns>Selected rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int IntegerVector() =>
        VectorOperators.Filter<long, Int64VectorKernel>(_integers, VectorComparison.Less, IntegerThreshold, VectorExecution.Vector, _destination, CancellationToken.None);

    /// <summary>Filters doubles one logical row at a time.</summary>
    /// <returns>Selected rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int DoubleScalar() =>
        VectorOperators.Filter<double, DoubleVectorKernel>(_doubles, VectorComparison.GreaterOrEqual, DoubleThreshold, VectorExecution.Scalar, _destination, CancellationToken.None);

    /// <summary>Filters doubles with the vector kernels.</summary>
    /// <returns>Selected rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int DoubleVector() =>
        VectorOperators.Filter<double, DoubleVectorKernel>(_doubles, VectorComparison.GreaterOrEqual, DoubleThreshold, VectorExecution.Vector, _destination, CancellationToken.None);
}
