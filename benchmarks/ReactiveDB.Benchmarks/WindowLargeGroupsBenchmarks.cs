// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures partition-clipped peer group frames.</summary>
[MemoryDiagnoser]
public class WindowLargeGroupsBenchmarks
{
    /// <summary>Materializes the aggregate values for every input row.</summary>
    /// <returns>The resulting rows.</returns>
    [Benchmark]
    public async Task<object> LargeOffset() => await new Database().Current.QuerySql(
        "SELECT SUM(i) OVER (ORDER BY i GROUPS BETWEEN 2147483648 PRECEDING AND CURRENT ROW) AS total FROM range(1000) t(i)",
        CancellationToken.None).ToArrayAsync();
}
