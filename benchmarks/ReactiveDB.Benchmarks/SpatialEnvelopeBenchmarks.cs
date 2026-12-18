// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares sparse hierarchy queries with a direct envelope scan.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Spatial envelope benchmarks")]
public class SpatialEnvelopeBenchmarks
{
    /// <summary>Entry count.</summary>
    private const int Size = 10_000;

    /// <summary>Query midpoint.</summary>
    private const int Midpoint = 5_000;

    /// <summary>Benchmark state.</summary>
    private KeyValuePair<int, SpatialEnvelope>[] _entries = [];

    /// <summary>Benchmark state.</summary>
    private SpatialEnvelopeIndex<int> _index = null!;

    /// <summary>Benchmark state.</summary>
    private SpatialEnvelope _query;

    /// <summary>Constructs the immutable snapshot outside measured queries.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _entries = new KeyValuePair<int, SpatialEnvelope>[Size];
        for (var i = 0; i < Size; i++)
        {
            _entries[i] = new(i, new(i, i, i + 1, i + 1));
        }

        _index = new(_entries, CancellationToken.None);
        _query = new(Midpoint, Midpoint, Midpoint, Midpoint);
    }

    /// <summary>Materializes matches through the hierarchy.</summary>
    /// <returns>Matching keys.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public IReadOnlyList<int> Indexed() => _index.Search(_query, CancellationToken.None);

    /// <summary>Materializes the same envelope matches through a scan.</summary>
    /// <returns>Matching keys.</returns>
    [Benchmark(Baseline = true)]
    public int[] Scan()
    {
        var result = new List<int>();
        foreach (var entry in _entries)
        {
            if (entry.Value.Intersects(_query))
            {
                result.Add(entry.Key);
            }
        }

        return result.ToArray();
    }
}
