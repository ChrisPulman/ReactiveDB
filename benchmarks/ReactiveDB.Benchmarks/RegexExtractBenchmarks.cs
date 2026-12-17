// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bounded managed regex matching.</summary>
[MemoryDiagnoser]
public class RegexExtractBenchmarks
{
    /// <summary>Matches a repeated pattern over a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Match() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT regexp_extract('abc123 def456','[0-9]+') AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
