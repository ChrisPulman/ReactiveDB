// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures owned typed statistics materialization from decoded footer fields.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Stored bounds and counts")]
public class ParquetColumnStatisticsBenchmarks
{
    /// <summary>Null count field.</summary>
    private const int NullField = 3;

    /// <summary>Distinct count field.</summary>
    private const int DistinctField = 4;

    /// <summary>Modern maximum field.</summary>
    private const int MaximumField = 5;

    /// <summary>Modern minimum field.</summary>
    private const int MinimumField = 6;

    /// <summary>Independent decoded fields.</summary>
    private readonly Dictionary<int, object> _fields = new() { [NullField] = 0L, [DistinctField] = 1L, [MaximumField] = "z"u8.ToArray(), [MinimumField] = "a"u8.ToArray() };

    /// <summary>Materializes typed immutable statistics and copies stored bounds.</summary>
    /// <returns>Materialized statistics.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ParquetColumnStatistics Materialize() => ParquetColumnStatistics.Parse(_fields, 1);
}
