// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures recursive schema inference.</summary>
[MemoryDiagnoser]
public class JsonSchemaBenchmarks
{
    /// <summary>Materializes the inferred schema.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    public async Task<object?> Infer()
    {
        var rows = await new Database().Current.QuerySql("SELECT json_structure('[{\"a\":1},{\"a\":2.5,\"b\":[true,null]}]') AS schema", CancellationToken.None).ToArrayAsync();
        return rows[0]["schema"];
    }
}
