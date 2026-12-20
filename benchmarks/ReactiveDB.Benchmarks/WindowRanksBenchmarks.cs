// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares indexed window rank selection with sorting each requested frame.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Window rank selection")]
public class WindowRanksBenchmarks
{
    /// <summary>Lookups per invocation.</summary>
    private const int Lookups = 64;

    /// <summary>Distance between sampled frames.</summary>
    private const int Stride = 17;

    /// <summary>The deterministic source ranks.</summary>
    private int[] _ranks = [];

    /// <summary>The index constructed outside measured lookups.</summary>
    private SqlWindowRanks _index = null!;

    /// <summary>Gets or sets the source partition size.</summary>
    [Params(1024, 16_384)]
    public int Count { get; set; }

    /// <summary>Gets or sets the frame length.</summary>
    [Params(32, 512)]
    public int FrameLength { get; set; }

    /// <summary>Creates repeatable ranks and checks every measured lookup independently.</summary>
    /// <exception cref="InvalidOperationException">The indexed selection differs from sorting.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _ranks = new int[Count];
        const int multiplier = 1729;
        for (var i = 0; i < _ranks.Length; i++)
        {
            _ranks[i] = i * multiplier % Count;
        }

        _index = new(_ranks, CancellationToken.None);
        for (var i = 0; i < Lookups; i++)
        {
            var lower = i * Stride % (Count - FrameLength + 1);
            var ordinal = (i % FrameLength) + 1;
            var copy = _ranks.AsSpan(lower, FrameLength).ToArray();
            Array.Sort(copy);
            if (_index.Select(lower, lower + FrameLength, new(0, 0, -1), ordinal) != copy[ordinal - 1])
            {
                throw new InvalidOperationException("Window rank selection differs from sorted frame.");
            }
        }
    }

    /// <summary>Copies and sorts each frame for 64 rank lookups.</summary>
    /// <returns>A checksum consuming the selected ranks.</returns>
    [Benchmark(Baseline = true, OperationsPerInvoke = Lookups)]
    public int SortEachFrame()
    {
        var checksum = 0;
        for (var i = 0; i < Lookups; i++)
        {
            var copy = _ranks.AsSpan(i * Stride % (Count - FrameLength + 1), FrameLength).ToArray();
            Array.Sort(copy);
            checksum += copy[i % FrameLength];
        }

        return checksum;
    }

    /// <summary>Selects 64 ranks from the prebuilt index without copying frames.</summary>
    /// <returns>A checksum consuming the selected ranks.</returns>
    [Benchmark(OperationsPerInvoke = Lookups)]
    public int SelectRanks()
    {
        var checksum = 0;
        for (var i = 0; i < Lookups; i++)
        {
            var lower = i * Stride % (Count - FrameLength + 1);
            checksum += _index.Select(lower, lower + FrameLength, new(0, 0, -1), (i % FrameLength) + 1);
        }

        return checksum;
    }

    /// <summary>Measures index construction separately from selection.</summary>
    [Benchmark]
    public void ConstructIndex() => _index = new(_ranks, CancellationToken.None);
}
