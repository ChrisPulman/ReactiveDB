// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binding and materializing query diagnostics.</summary>
[MemoryDiagnoser]
public class ExplainBenchmarks
{
    /// <summary>Materializes the diagnostic rows without reading the range.</summary>
    /// <returns>Diagnostic rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Bind() =>
        new Database().Current.QuerySql("EXPLAIN SELECT range FROM range(1000000) WHERE range > 10 ORDER BY range LIMIT 5", CancellationToken.None).ToArrayAsync().AsTask();
}
