// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures raw physical Bloom membership.</summary>
[System.Diagnostics.DebuggerDisplay("Parquet Bloom membership")]
[MemoryDiagnoser]
public class ParquetBloomFilterBenchmarks
{
    /// <summary>Block bytes.</summary>
    private const int BlockSize = 32;

    /// <summary>Owned filter.</summary>
    private readonly ParquetBloomFilter _filter = new(BlockSize);

    /// <summary>Physical value.</summary>
    private readonly byte[] _value = [1, 2];

    /// <summary>Builds and probes one block.</summary>
    /// <returns>Membership result.</returns>
    [Benchmark]
    public bool Probe()
    {
        _filter.Add(_value);
        return _filter.MightContain(_value);
    }
}
