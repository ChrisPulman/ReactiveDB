// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized wildcard traversal.</summary>
[MemoryDiagnoser]
public class JsonWildcardTableBenchmarks
{
    /// <summary>Projects selected wildcard output.</summary>
    /// <returns>Materialized values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Wildcards() =>
        new Database().Current.QuerySql("SELECT value FROM json_tree('[1,2,3]', '$[*]')", CancellationToken.None).ToArrayAsync();
}
