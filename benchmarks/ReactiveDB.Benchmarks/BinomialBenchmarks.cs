// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures integer arithmetic SQL functions.</summary>
[MemoryDiagnoser]
public class BinomialBenchmarks
{
    /// <summary>Materializes exact binomial results.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Coefficients() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT binom(130,i % 66) AS coefficient FROM range(1024) r(i)",
        CancellationToken.None);
}
