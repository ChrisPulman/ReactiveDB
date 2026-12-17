// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures URL codec expressions over generated rows.</summary>
[MemoryDiagnoser]
public class UrlCodecBenchmarks
{
    /// <summary>Encodes and materializes URL components.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Encode() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT url_encode('café /+' || i) AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Decodes and materializes URL components.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Decode() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT url_decode('caf%C3%A9%20%2F%2B' || i) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
