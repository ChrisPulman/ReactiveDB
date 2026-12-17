// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures nested tolerant scalar binding and materialization.</summary>
[MemoryDiagnoser]
public class TryBindBenchmarks
{
    /// <summary>Materializes nested tolerant deterministic expressions.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Evaluate() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT TRY(TRY(ABS(i))) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
