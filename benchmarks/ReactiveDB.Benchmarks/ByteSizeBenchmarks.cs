// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures byte-size formatting over generated rows.</summary>
[MemoryDiagnoser]
public class ByteSizeBenchmarks
{
    /// <summary>Formats 1,024 byte counts.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Format() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT format_bytes(i * 16000) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
