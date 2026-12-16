// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures conditional struct field expansion.</summary>
[MemoryDiagnoser]
public class ComputedStructBenchmarks
{
    /// <summary>Expands conditional fields over a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Expand() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT s.* FROM (SELECT IF(i%2=0,struct_pack(a := i),struct_pack(a := 0)) AS s FROM range(1024) r(i)) q",
        CancellationToken.None);
}
