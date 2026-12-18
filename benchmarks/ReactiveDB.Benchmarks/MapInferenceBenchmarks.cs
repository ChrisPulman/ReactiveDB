// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL map type introspection.</summary>
[MemoryDiagnoser]
public class MapInferenceBenchmarks
{
    /// <summary>Materializes the inferred map declaration.</summary>
    /// <returns>Type declaration.</returns>
    [Benchmark]
    public async Task<object?> Infer()
    {
        var row = await new Database().Current.QuerySql("SELECT TYPEOF(MAP(['a'],[1])) AS result", CancellationToken.None).SingleAsync();
        return row["result"];
    }
}
