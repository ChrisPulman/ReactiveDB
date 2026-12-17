// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures declared SQL type inspection over generated rows.</summary>
[MemoryDiagnoser]
public class TypeInspectionBenchmarks
{
    /// <summary>Projects type names with retained scalar declarations.</summary>
    /// <returns>Stored row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> DeclaredTypes() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT typeof(i) AS t, pg_typeof(NULL::DECIMAL(9,2)) AS n FROM range(1024) r(i)",
        CancellationToken.None);
}
