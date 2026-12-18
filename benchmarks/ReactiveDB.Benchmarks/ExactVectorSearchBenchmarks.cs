// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bounded exact vector ranking.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Exact vector search")]
public sealed class ExactVectorSearchBenchmarks
{
    /// <summary>Dataset size.</summary>
    private const int Count = 1024;

    /// <summary>Vector width.</summary>
    private const int Dimension = 2;

    /// <summary>Nearest result count.</summary>
    private const int Limit = 10;

    /// <summary>Immutable dataset.</summary>
    private readonly ExactVectorIndex<int> _index = Create();

    /// <summary>Ranks the dataset.</summary>
    /// <returns>Nearest count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Search() => _index.Search([1, 1], Limit, VectorSearchMetric.Euclidean, static _ => true, CancellationToken.None).Length;

    /// <summary>Creates the reference corpus.</summary>
    /// <returns>Index.</returns>
    private static ExactVectorIndex<int> Create()
    {
        var entries = new KeyValuePair<int, float[]>[Count];
        for (var i = 0; i < Count; i++)
        {
            entries[i] = new(i, [i, 1]);
        }

        return new(entries, Dimension);
    }
}
