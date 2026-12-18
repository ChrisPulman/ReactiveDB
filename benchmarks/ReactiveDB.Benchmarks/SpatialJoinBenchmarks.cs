// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures spatial candidate pruning with result materialization.</summary>
[MemoryDiagnoser]
public class SpatialJoinBenchmarks
{
    /// <summary>Number of indexed points.</summary>
    private const int Size = 1024;

    /// <summary>Measures building and probing a spatial snapshot.</summary>
    /// <returns>Materialized matching pair count.</returns>
    [Benchmark]
    public int Join()
    {
        var rows = new KeyValuePair<int, SpatialEnvelope>[Size];
        for (var key = 0; key < Size; key++)
        {
            rows[key] = new(key, new(key, key, key, key));
        }

        var index = new SpatialEnvelopeIndex<int>(rows, CancellationToken.None);
        var result = new List<(int, int)>();
        foreach (var pair in SpatialJoin.Execute(rows, index, static (left, right) => left == right, CancellationToken.None))
        {
            result.Add(pair);
        }

        return result.Count;
    }
}
