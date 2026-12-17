// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized full-pattern predicate results.</summary>
[MemoryDiagnoser]
public class SimilarBenchmarks
{
    /// <summary>Evaluates full regular expression matches.</summary>
    /// <returns>Materialized query results.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Match() =>
        new Database().Current.QuerySql("SELECT CAST(i AS VARCHAR) SIMILAR TO '[0-9]+' AS matched FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync();
}
