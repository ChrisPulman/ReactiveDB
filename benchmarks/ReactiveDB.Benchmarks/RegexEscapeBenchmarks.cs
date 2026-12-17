// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures regular-expression literal quoting over generated rows.</summary>
[MemoryDiagnoser]
public class RegexEscapeBenchmarks
{
    /// <summary>Quotes a URL on each row.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Escape() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT regexp_escape('https://example.org/a?b=1') AS v FROM range(1024) r(i)",
        CancellationToken.None);

    /// <summary>Splits a sentence on a regular expression on each row.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Split() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT string_split_regex('hello world; 42', ';? ') AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
