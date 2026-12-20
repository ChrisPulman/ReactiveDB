// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares the scalar reference and vectorized grouped integer aggregation.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Vector grouped aggregates")]
public class VectorGroupedAggregateBenchmarks
{
    /// <summary>Grouping keys.</summary>
    private VectorBatch<long> _keys;

    /// <summary>Aggregated values.</summary>
    private VectorBatch<long> _values;

    /// <summary>Gets or sets the number of physical rows.</summary>
    [Params(2048, 65_536)]
    public int Rows { get; set; }

    /// <summary>Gets or sets the key shape.</summary>
    [Params(VectorBenchmarkInputs.Flat, VectorBenchmarkInputs.Dictionary, VectorBenchmarkInputs.Constant)]
    public string Keys { get; set; } = VectorBenchmarkInputs.Flat;

    /// <summary>Creates the inputs.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _keys = VectorBenchmarkInputs.Integers(Keys, Rows);
        _values = VectorBenchmarkInputs.Integers(VectorBenchmarkInputs.Masked, Rows);
    }

    /// <summary>Groups one logical row at a time.</summary>
    /// <returns>Number of groups.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Scalar() => Group(VectorExecution.Scalar);

    /// <summary>Groups with encoding-aware kernels.</summary>
    /// <returns>Number of groups.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Vector() => Group(VectorExecution.Vector);

    /// <summary>Aggregates the input into fresh groups.</summary>
    /// <param name="mode">Implementation.</param>
    /// <returns>Number of groups.</returns>
    private int Group(VectorExecution mode)
    {
        var aggregate = new Int64GroupedAggregate();
        aggregate.Add(_keys, _values, mode, CancellationToken.None);
        return aggregate.Count;
    }
}
