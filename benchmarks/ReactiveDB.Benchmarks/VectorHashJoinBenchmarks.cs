// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures typed join build, probe and bounded duplicate emission.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Vector hash join")]
public class VectorHashJoinBenchmarks
{
    /// <summary>Maximum pairs emitted per read.</summary>
    private const int OutputCapacity = 256;

    /// <summary>Reusable bounded output.</summary>
    private readonly VectorJoinMatch[] _output = new VectorJoinMatch[OutputCapacity];

    /// <summary>Prepared keys.</summary>
    private VectorBatch<long> _batch;

    /// <summary>Gets or sets the input size.</summary>
    [Params(2048, 16_384)]
    public int Rows { get; set; }

    /// <summary>Gets or sets the duplicate factor.</summary>
    [Params(1, 4)]
    public int Duplicates { get; set; }

    /// <summary>Prepares typed flat input outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var keys = new long[Rows];
        for (var row = 0; row < keys.Length; row++)
        {
            keys[row] = row / Duplicates;
        }

        _batch = new(VectorColumns.Flat<long>(keys, null), null);
    }

    /// <summary>Builds an index and drains the self join.</summary>
    /// <returns>Number of emitted pairs.</returns>
    [Benchmark]
    public int Join()
    {
        var join = new VectorHashJoin(_batch, _batch, CancellationToken.None);
        var total = 0;
        int count;
        while ((count = join.Read(_output, CancellationToken.None)) != 0)
        {
            total += count;
        }

        return total;
    }
}
