// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures list bit position reduction.</summary>
[MemoryDiagnoser]
public class ListBitStringBenchmarks
{
    /// <summary>Materializes bit strings across a thousand rows.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Aggregate() =>
        new Database().Current.QuerySql("SELECT list_aggregate([i,i+2], 'bitstring_agg', 0, 1002) AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
