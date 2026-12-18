// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures enumeration projections over typed inputs.</summary>
[MemoryDiagnoser]
public class SqlEnumFunctionsBenchmarks
{
    /// <summary>Materializes code and domain inspection results.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    public async Task<object> Project()
    {
        var domain = new SqlEnumDomain("catalog", "main", "status", ["open", "closed"]);
        object[] values = [domain.CreateValue("open"), domain.CreateValue(null)];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        return await values.ToAsyncEnumerable().QuerySql("SELECT enum_code(v), enum_first(v), enum_last(v), enum_range(v), enum_range_boundary(NULL,v) FROM inputs", columns).ToArrayAsync();
    }
}
