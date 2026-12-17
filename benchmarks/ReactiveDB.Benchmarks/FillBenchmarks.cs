// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized interpolation output.</summary>
[MemoryDiagnoser]
public class FillBenchmarks
{
    /// <summary>Interpolates a numeric sequence.</summary>
    /// <returns>Materialized output rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Fill() => new Database().Current.QuerySql(
        "SELECT fill(CASE WHEN i % 3 = 0 THEN i ELSE NULL END) OVER (ORDER BY i) AS v FROM range(1000) t(i)",
        CancellationToken.None).ToArrayAsync();
}
