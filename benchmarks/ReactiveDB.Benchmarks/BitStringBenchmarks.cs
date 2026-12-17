// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bit sequence projections.</summary>
[MemoryDiagnoser]
public class BitStringBenchmarks
{
    /// <summary>Replaces a bit in a thousand projected values.</summary>
    /// <returns>Inserted rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ReplaceBits() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT set_bit('0110010',i % 7,1) AS b FROM range(1024) r(i)",
        CancellationToken.None);
}
