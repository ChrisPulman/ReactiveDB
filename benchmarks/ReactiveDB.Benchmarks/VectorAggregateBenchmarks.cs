// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares the scalar reference and vectorized SUM, COUNT, MIN and MAX over prepared batches.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Vector aggregates")]
public class VectorAggregateBenchmarks
{
    /// <summary>Integer input.</summary>
    private VectorBatch<long> _integers;

    /// <summary>Double input.</summary>
    private VectorBatch<double> _doubles;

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
    }

    /// <summary>Reduces integers one logical row at a time.</summary>
    /// <returns>Exact sum.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Int128 IntegerScalar() => Reduce(VectorExecution.Scalar).Sum;

    /// <summary>Reduces integers with the vector kernels.</summary>
    /// <returns>Exact sum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Int128 IntegerVector() => Reduce(VectorExecution.Vector).Sum;

    /// <summary>Reduces doubles one logical row at a time.</summary>
    /// <returns>Ordered sum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public double DoubleScalar() => ReduceDoubles(VectorExecution.Scalar).Sum;

    /// <summary>Reduces doubles with the vector kernels.</summary>
    /// <returns>Ordered sum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public double DoubleVector() => ReduceDoubles(VectorExecution.Vector).Sum;

    /// <summary>Reduces the integer input.</summary>
    /// <param name="mode">Implementation.</param>
    /// <returns>Statistics.</returns>
    private Int64Reduction Reduce(VectorExecution mode)
    {
        var state = default(Int64Aggregate);
        VectorOperators.Reduce(_integers, mode, ref state, CancellationToken.None);
        return state.Result;
    }

    /// <summary>Reduces the double input.</summary>
    /// <param name="mode">Implementation.</param>
    /// <returns>Statistics.</returns>
    private DoubleReduction ReduceDoubles(VectorExecution mode)
    {
        var state = default(DoubleAggregate);
        VectorOperators.Reduce(_doubles, mode, ref state, CancellationToken.None);
        return state.Result;
    }
}
