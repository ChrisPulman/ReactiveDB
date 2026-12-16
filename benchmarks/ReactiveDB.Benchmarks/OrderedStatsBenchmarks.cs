// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL median and mode over generated values.</summary>
[MemoryDiagnoser]
public class OrderedStatsBenchmarks
{
    /// <summary>Reusable empty catalog for generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Computes the median of ten thousand integers.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Median() =>
        Snapshot.QuerySql("SELECT median(i) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Computes a mode across repeated values.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Mode() =>
        Snapshot.QuerySql("SELECT mode(i % 100) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Computes median and mode over generated list values.</summary>
    /// <returns>Scalar results.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Lists() =>
        Snapshot.QuerySql("SELECT list_median(range(10000)) AS middle, list_mode(range(10000)) AS frequent", CancellationToken.None).SingleAsync();
}
