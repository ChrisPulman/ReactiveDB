// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares SQL pair storage with preboxed cells at different duplicate rates.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Distinct pairs, cardinality={Cardinality}")]
public class DistinctPairBenchmarks
{
    /// <summary>Probes per reduction.</summary>
    private const int Rows = 4096;

    /// <summary>Input values shared by both implementations.</summary>
    private object[] _cells = [];

    /// <summary>Gets or sets the number of unique pairs.</summary>
    [Params(8, 512, Rows)]
    public int Cardinality { get; set; }

    /// <summary>Boxes each input outside the measured loop.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _cells = new object[Rows];
        for (var index = 0; index < Rows; index++)
        {
            _cells[index] = index % Cardinality;
        }
    }

    /// <summary>Uses the former two-element array key.</summary>
    /// <returns>Distinct pair count.</returns>
    [Benchmark(Baseline = true)]
    public int ArrayKeys()
    {
        var seen = new HashSet<object?[]>(SqlKeyComparer.Instance);
        foreach (var cell in _cells)
        {
            _ = seen.Add([cell, cell]);
        }

        return seen.Count;
    }

    /// <summary>Stores both cells in the hash entry.</summary>
    /// <returns>Distinct pair count.</returns>
    [Benchmark]
    public int InlineKeys()
    {
        var seen = new HashSet<SqlReductionPair>();
        foreach (var cell in _cells)
        {
            _ = SqlReductionBudget.Add(seen, new(cell, cell), null);
        }

        return seen.Count;
    }
}
