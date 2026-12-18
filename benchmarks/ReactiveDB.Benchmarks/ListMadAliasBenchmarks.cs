// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures array median absolute deviation materialization.</summary>
[MemoryDiagnoser]
public class ListMadAliasBenchmarks
{
    /// <summary>Materializes deviations for a generated input.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Deviations() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT array_mad([i,i+2,i+4]) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
