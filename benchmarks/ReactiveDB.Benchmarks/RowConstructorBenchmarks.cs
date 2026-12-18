// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures heterogeneous tuple materialization.</summary>
[MemoryDiagnoser]
public class RowConstructorBenchmarks
{
    /// <summary>Materializes tuple results for a thousand rows.</summary>
    /// <returns>All projected rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task<object> Construct() => await new Database().Current.QuerySql(
        "SELECT ROW(i, 'value', NULL) AS tuple_value FROM range(1024) t(i)",
        CancellationToken.None).ToArrayAsync();
}
