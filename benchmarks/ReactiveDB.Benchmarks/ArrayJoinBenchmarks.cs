// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures array conversion to text.</summary>
[MemoryDiagnoser]
public class ArrayJoinBenchmarks
{
    /// <summary>Joins a range of values.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Join() =>
        new Database().Current.QuerySql("SELECT array_to_string(range(1000), '-') AS value", CancellationToken.None).ToArrayAsync().AsTask();
}
