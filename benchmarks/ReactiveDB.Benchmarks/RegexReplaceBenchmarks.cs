// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bounded replacement materialization.</summary>
[MemoryDiagnoser]
public class RegexReplaceBenchmarks
{
    /// <summary>Materializes replaced values.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Replace() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT regexp_replace('abc123def456','[0-9]+','X','g') AS value FROM range(1024) r(i)",
        CancellationToken.None);
}
