// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized nested wildcard extraction.</summary>
[MemoryDiagnoser]
public class JsonWildcardBenchmarks
{
    /// <summary>Extracts all nested values.</summary>
    /// <returns>Materialized results.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Nested() =>
        new Database().Current.QuerySql("""SELECT json_extract('{"a":[{"x":[1,2]},{"x":[3,4]}]}','$.a[*].x[*]') FROM range(1000)""", CancellationToken.None).ToArrayAsync();
}
