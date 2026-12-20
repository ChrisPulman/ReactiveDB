// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures stable integer batch sorting and bounded top-N selection.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Vector ordering")]
public class VectorOrderingBenchmarks
{
    /// <summary>Prepared integer input.</summary>
    private VectorBatch<long> _batch;

    /// <summary>Output physical indices.</summary>
    private int[] _destination = [];

    /// <summary>Gets or sets the number of input rows.</summary>
    [Params(2048, 65_536)]
    public int Rows { get; set; }

    /// <summary>Gets or sets the encoding and selection shape.</summary>
    [Params(VectorBenchmarkInputs.Flat, VectorBenchmarkInputs.Masked, VectorBenchmarkInputs.Dictionary, VectorBenchmarkInputs.Selection, VectorBenchmarkInputs.Constant)]
    public string Shape { get; set; } = VectorBenchmarkInputs.Flat;

    /// <summary>Creates borrowed inputs outside the timed path.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _batch = VectorBenchmarkInputs.Integers(Shape, Rows);
        _destination = new int[_batch.Count];
    }

    /// <summary>Orders every logical row.</summary>
    /// <returns>Rows written.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Sort() => VectorOrdering.Sort(_batch, false, false, _destination, CancellationToken.None);

    /// <summary>Selects the first ten ordered rows.</summary>
    /// <returns>Rows written.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int TopTen()
    {
        const int Limit = 10;
        return VectorOrdering.Top(_batch, Limit, false, false, _destination, CancellationToken.None);
    }
}
