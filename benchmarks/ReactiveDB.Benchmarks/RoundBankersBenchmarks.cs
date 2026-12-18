// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures half-to-even rounding through its compact alias.</summary>
[MemoryDiagnoser]
public class RoundBankersBenchmarks
{
    /// <summary>Materializes rounded decimal values.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> DecimalTies() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT ROUNDBANKERS(i * 0.125, 2) AS r FROM range(1024) r(i)",
        CancellationToken.None);
}
