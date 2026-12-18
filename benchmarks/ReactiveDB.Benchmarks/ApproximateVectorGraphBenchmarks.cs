// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Materializes bounded graph and exact search results for a deterministic fixture.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Managed proximity graph")]
public class ApproximateVectorGraphBenchmarks
{
    /// <summary>Fixture parameter 64.</summary>
    private const int Value64 = 64;

    /// <summary>Fixture parameter 16.</summary>
    private const int Value16 = 16;

    /// <summary>Fixture parameter 8.</summary>
    private const int Value8 = 8;

    /// <summary>Fixture parameter 5.</summary>
    private const int Value5 = 5;

    /// <summary>Fixture parameter 2.</summary>
    private const int Value2 = 2;

    /// <summary>Fixture size.</summary>
    private const int Count = 256;

    /// <summary>Graph fixture.</summary>
    private ApproximateVectorGraph<int> _graph = null!;

    /// <summary>Exact fixture.</summary>
    private ExactVectorIndex<int> _exact = null!;

    /// <summary>Builds deterministic clustered vectors.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var entries = new KeyValuePair<int, float[]>[Count];
        for (var index = 0; index < Count; index++)
        {
            entries[index] = new(index, [index + 1, 1]);
        }

        _graph = new(entries, Value2, Value8, VectorSearchMetric.Euclidean, 0, CancellationToken.None);
        _exact = new(entries, Value2);
    }

    /// <summary>Measures bounded traversal.</summary>
    /// <returns>Materialized hit count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Graph() => _graph.Search([Value16, 1], Value5, Value64, CancellationToken.None).Length;

    /// <summary>Measures the exact baseline.</summary>
    /// <returns>Materialized hit count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Exact() => _exact.Search([Value16, 1], Value5, VectorSearchMetric.Euclidean, static _ => true, CancellationToken.None).Length;

    /// <summary>Measures recall against the exact baseline.</summary>
    /// <returns>Recall fraction.</returns>
    [Benchmark]
    public double Recall()
    {
        var expected = _exact.Search([Value16, 1], Value5, VectorSearchMetric.Euclidean, static _ => true, CancellationToken.None);
        var actual = _graph.Search([Value16, 1], Value5, Value64, CancellationToken.None);
        var matches = 0;
        foreach (var hit in actual)
        {
            foreach (var reference in expected)
            {
                if (hit.Key != reference.Key)
                {
                    continue;
                }

                matches++;
                break;
            }
        }

        return matches / (double)Value5;
    }
}
