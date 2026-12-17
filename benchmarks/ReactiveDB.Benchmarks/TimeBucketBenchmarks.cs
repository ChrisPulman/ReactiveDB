// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures aligned temporal bucket calculations.</summary>
[MemoryDiagnoser]
public class TimeBucketBenchmarks
{
    /// <summary>Computes fixed and month boundaries over a thousand rows.</summary>
    /// <returns>Output count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Bucket() => new Database().Current.QuerySql(
        "SELECT time_bucket(INTERVAL '2 months',DATE '1992-04-20') AS m, time_bucket(INTERVAL '1 hour',TIMESTAMP '1992-04-20 15:26:00') AS h FROM range(1024) t(i)",
        CancellationToken.None).CountAsync();
}
