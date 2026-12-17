// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of transformed nested structs.</summary>
[MemoryDiagnoser]
public class JsonStructValueBenchmarks
{
    /// <summary>Reads an immutable object nested in a SQL list.</summary>
    /// <returns>Materialized value.</returns>
    [Benchmark]
    public async Task<object?> Transform()
    {
        var row = await new Database().Current.QuerySql("SELECT json_transform('[{\"a\":1}]', '[{\"a\":\"INTEGER\"}]') AS v", CancellationToken.None).SingleAsync();
        return row["v"];
    }
}
