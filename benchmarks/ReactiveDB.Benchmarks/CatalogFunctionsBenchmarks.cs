// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures catalog context projection across a range.</summary>
[MemoryDiagnoser]
public class CatalogFunctionsBenchmarks
{
    /// <summary>Projects a literal catalog name.</summary>
    /// <returns>Rows materialized.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Literal() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT 'reactivedb' AS db FROM range(1024)",
        CancellationToken.None);

    /// <summary>Projects the current catalog name.</summary>
    /// <returns>Rows materialized.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Catalog() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT current_database() AS db FROM range(1024)",
        CancellationToken.None);
}

