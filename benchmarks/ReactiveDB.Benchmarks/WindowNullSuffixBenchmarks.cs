// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binding and materializing a null-skipping window.</summary>
[MemoryDiagnoser]
public class WindowNullSuffixBenchmarks
{
    /// <summary>Materializes the preceding non-null value.</summary>
    /// <returns>Window query results.</returns>
    [Benchmark]
    public async Task<object?> BindAndExecute()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT LAG(v IGNORE NULLS) OVER (ORDER BY id) AS result FROM (VALUES (1, 7), (2, NULL), (3, 9)) t(id, v)",
            CancellationToken.None).ToArrayAsync();
        return rows[2]["result"];
    }
}
