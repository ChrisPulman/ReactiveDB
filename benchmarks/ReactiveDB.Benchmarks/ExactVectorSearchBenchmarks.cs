// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bounded exact vector ranking.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Exact vector search")]
public class ExactVectorSearchBenchmarks
{
    /// <summary>Dataset size.</summary>
    private const int Count = 1024;

    /// <summary>Vector width.</summary>
    private const int SmallDimension = 2;

    /// <summary>Compact embedding width.</summary>
    private const int MediumDimension = 128;

    /// <summary>Full embedding width.</summary>
    private const int LargeDimension = 768;

    /// <summary>Nearest result count.</summary>
    private const int Limit = 10;

    /// <summary>Immutable dataset.</summary>
    private ExactVectorIndex<int> _index = null!;

    /// <summary>Query vector.</summary>
    private float[] _query = [];

    /// <summary>Gets or sets the vector width.</summary>
    [Params(SmallDimension, MediumDimension, LargeDimension)]
    public int Dimension { get; set; }

    /// <summary>Builds a deterministic corpus outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _index = Create(Dimension);
        _query = new float[Dimension];
        Array.Fill(_query, 1F);
    }

    /// <summary>Ranks the dataset.</summary>
    /// <returns>Nearest count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Search() => _index.Search(_query, Limit, VectorSearchMetric.Euclidean, static _ => true, CancellationToken.None).Length;

    /// <summary>Creates the reference corpus.</summary>
    /// <param name="dimension">Vector width.</param>
    /// <returns>Index.</returns>
    private static ExactVectorIndex<int> Create(int dimension)
    {
        var entries = new KeyValuePair<int, float[]>[Count];
        for (var i = 0; i < Count; i++)
        {
            var vector = new float[dimension];
            for (var coordinate = 0; coordinate < dimension; coordinate++)
            {
                vector[coordinate] = i + coordinate;
            }

            entries[i] = new(i, vector);
        }

        return new(entries, dimension);
    }
}
