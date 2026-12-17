// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized composite column inference.</summary>
[MemoryDiagnoser]
public class InferenceDepthBenchmarks
{
    /// <summary>Creates and reads an inferred nested structural column.</summary>
    /// <returns>Materialized structural value.</returns>
    [Benchmark]
    public async Task<object?> Infer()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE inferred AS SELECT struct_pack(a := [1,2], child := struct_pack(b := 3)) AS v", CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT v FROM inferred", CancellationToken.None).SingleAsync();
        return row["v"];
    }
}
