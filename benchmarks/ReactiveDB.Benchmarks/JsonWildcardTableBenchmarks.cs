// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized wildcard traversal.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("JSON wildcard traversal")]
public class JsonWildcardTableBenchmarks
{
    /// <summary>Selected array size.</summary>
    private const int MatchCount = 512;

    /// <summary>Many-match traversal statement.</summary>
    private readonly string _sql = $"SELECT value FROM json_tree('[{string.Join(",", Enumerable.Range(0, MatchCount))}]', '$[*]')";

    /// <summary>Projects selected wildcard output.</summary>
    /// <returns>Materialized values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Wildcards() =>
        new Database().Current.QuerySql(_sql, CancellationToken.None).ToArrayAsync();
}
