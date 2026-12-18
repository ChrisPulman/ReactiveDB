// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures recursive JSON cleanup with materialized results.</summary>
[MemoryDiagnoser]
public class JsonCleanBenchmarks
{
    /// <summary>Sorts nested object keys and removes null members.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Clean() =>
        new Database().Current.QuerySql(
            """SELECT json_normalize('{"z":[{"b":2,"a":1}],"a":null}'), json_strip_nulls('{"z":[null,{"a":null,"b":2}]}') FROM range(1000) r(i)""",
            CancellationToken.None).ToArrayAsync().AsTask();
}
