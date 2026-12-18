// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of recursive type replacement.</summary>
[MemoryDiagnoser]
public class ReplaceTypeBenchmarks
{
    /// <summary>Stores each recursively converted list in a materialized table.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Replace() => new Database().ExecuteSqlAsync(
        "CREATE TABLE converted AS SELECT replace_type([i::VARCHAR], NULL::VARCHAR, NULL::INTEGER) AS result FROM range(1024) r(i)",
        CancellationToken.None);
}
