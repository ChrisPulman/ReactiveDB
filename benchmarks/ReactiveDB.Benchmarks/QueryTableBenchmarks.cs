// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of literal catalog union sources.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("QueryTable catalog union")]
public class QueryTableBenchmarks
{
    /// <summary>Catalog shared by benchmark iterations.</summary>
    private Database _database = null!;

    /// <summary>Creates a stable catalog input.</summary>
    /// <returns>Completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        _database = new();
        await _database.ExecuteSqlAsync("CREATE TABLE items AS SELECT i FROM range(1024) r(i)", CancellationToken.None);
    }

    /// <summary>Materializes both list entries.</summary>
    /// <returns>Materialized rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Materialize() => _database.Current.QuerySql(
        "SELECT * FROM query_table(['items','items'], by_name=true)",
        CancellationToken.None).ToArrayAsync();
}
