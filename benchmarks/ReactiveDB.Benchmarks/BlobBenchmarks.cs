// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binary SQL conversions.</summary>
[MemoryDiagnoser]
public class BlobBenchmarks
{
    /// <summary>Encodes and round trips text over a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> RoundTrip() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT decode(from_base64(to_base64(encode('hello')))) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
