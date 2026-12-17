// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures pathname expression materialization.</summary>
[MemoryDiagnoser]
public class PathFunctionBenchmarks
{
    /// <summary>Splits portable pathnames.</summary>
    /// <returns>Inserted rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Components() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT parse_path('/data/reports/item.csv') AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
