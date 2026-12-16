// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures product reductions over generated data.</summary>
[MemoryDiagnoser]
public class ProductBenchmarks
{
    /// <summary>Reusable empty catalog for generated series.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Multiplies a progression using the series reduction.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Range() =>
        Snapshot.QuerySql("SELECT product(i) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Multiplies the same progression through the general aggregate path.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> ScannedRange() =>
        Snapshot.QuerySql("SELECT product(i) AS value FROM range(10000) t(i) WHERE i >= 0", CancellationToken.None).SingleAsync();

    /// <summary>Multiplies generated values close to one.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Series() =>
        Snapshot.QuerySql("SELECT product(1 + (i % 2) * 0.0001) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Multiplies the same generated values with a filter.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Filtered() =>
        Snapshot.QuerySql("SELECT product(1 + (i % 2) * 0.0001) FILTER (WHERE i % 2 = 0) AS value FROM range(10000) t(i)", CancellationToken.None).SingleAsync();

    /// <summary>Multiplies a generated list.</summary>
    /// <returns>Scalar result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> List() =>
        Snapshot.QuerySql("SELECT list_product(range(1,171)) AS value", CancellationToken.None).SingleAsync();
}
