// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures the uniform series shortcut and streamed frequencies.</summary>
[MemoryDiagnoser]
public class EntropyBenchmarks
{
    /// <summary>Reads distinct values directly from series bounds.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Uniform() =>
        new Database().Current.QuerySql("SELECT entropy(i) FROM range(4096) t(i)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Counts the same values through a computed expression.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Computed() =>
        new Database().Current.QuerySql("SELECT entropy(i + 1) FROM range(4096) t(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
