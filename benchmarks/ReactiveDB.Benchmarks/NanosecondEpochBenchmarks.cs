// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized exact nanosecond epoch round trips.</summary>
[MemoryDiagnoser]
public class NanosecondEpochBenchmarks
{
    /// <summary>Materializes each sub-tick result into a table.</summary>
    /// <returns>Inserted rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> RoundTrip() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT epoch_ns(make_timestamp_ns(i)) AS n FROM range(1024) t(i)",
        CancellationToken.None);
}
