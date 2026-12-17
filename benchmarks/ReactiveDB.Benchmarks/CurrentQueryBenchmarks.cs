// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized statement introspection.</summary>
[MemoryDiagnoser]
public class CurrentQueryBenchmarks
{
    /// <summary>Materializes the returned statement text.</summary>
    /// <returns>Result row.</returns>
    [Benchmark]
    public async Task<object?> Statement() => (await new Database().Current.QuerySql("SELECT current_query() AS v", CancellationToken.None).SingleAsync())["v"];
}
