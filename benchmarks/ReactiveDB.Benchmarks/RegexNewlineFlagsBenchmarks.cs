// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures newline-sensitive bounded matching.</summary>
[MemoryDiagnoser]
public class RegexNewlineFlagsBenchmarks
{
    /// <summary>Materializes newline-enabled matches.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Match() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT regexp_full_match('hello world','hello.world','s') AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
