// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized tolerant scalar evaluation.</summary>
[MemoryDiagnoser]
public class TryExpressionBenchmarks
{
    /// <summary>Materializes tolerant integer casts for generated rows.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Evaluate() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT TRY(CAST(CAST(i AS VARCHAR) AS INTEGER)) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
