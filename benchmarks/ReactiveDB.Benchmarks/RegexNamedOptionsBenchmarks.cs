// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures named extraction with newline matching.</summary>
[MemoryDiagnoser]
public class RegexNamedOptionsBenchmarks
{
    /// <summary>Materializes capture structs for a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Extract() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT regexp_extract('A\nB','(a.b)',['text'],'is') AS v FROM range(1024)",
        CancellationToken.None);
}
