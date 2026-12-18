// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures captured extension metadata projection.</summary>
[MemoryDiagnoser]
public class ExtensionCatalogVisibilityBenchmarks
{
    /// <summary>Materializes the captured catalog relation.</summary>
    /// <returns>Materialized metadata rows.</returns>
    [Benchmark]
    public async Task<int> Capture()
    {
        var database = new Database();
        var rows = await database.Current.QuerySql("SELECT * FROM information_schema.extensions", CancellationToken.None).ToArrayAsync();
        return rows.Length;
    }
}
