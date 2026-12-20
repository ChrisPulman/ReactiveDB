// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures recursive conversion of map collections and tolerant structs.</summary>
[MemoryDiagnoser]
public class NestedCastBenchmarks
{
    /// <summary>Converts a map collection before extracting a scalar.</summary>
    /// <returns>Converted value.</returns>
    [Benchmark]
    public async Task<object?> MapList()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT MAP_EXTRACT_VALUE((CAST([MAP(['1'], ['2'])] AS MAP(INTEGER, INTEGER)[]))[1], 1) AS value",
            CancellationToken.None).SingleAsync();
        return row["value"];
    }

    /// <summary>Measures tolerant conversion failure in a nested struct.</summary>
    /// <returns>Null result.</returns>
    [Benchmark]
    public async Task<object?> TolerantStruct()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT TRY_CAST(STRUCT_PACK(a := ['1', 'bad']) AS STRUCT(a INTEGER[])) AS value",
            CancellationToken.None).SingleAsync();
        return row["value"];
    }
}
