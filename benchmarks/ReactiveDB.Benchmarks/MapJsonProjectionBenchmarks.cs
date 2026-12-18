// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures map JSON projection over generated rows.</summary>
[MemoryDiagnoser]
public class MapJsonProjectionBenchmarks
{
    /// <summary>Serializes 1,024 objects.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Create() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT to_json(map(['value'], [i])) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
