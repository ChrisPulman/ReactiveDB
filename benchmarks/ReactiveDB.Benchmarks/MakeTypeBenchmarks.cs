// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized logical type construction.</summary>
[MemoryDiagnoser]
public class MakeTypeBenchmarks
{
    /// <summary>Constructs decimal type values for each row.</summary>
    /// <returns>The number of materialized rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Construct() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT make_type('DECIMAL', 10, 2) AS value FROM range(1024)",
        CancellationToken.None);
}
