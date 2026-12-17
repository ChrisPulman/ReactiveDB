// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures Unicode normalization across rows.</summary>
[MemoryDiagnoser]
public class UnicodeTextBenchmarks
{
    /// <summary>Runs both Unicode functions.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Normalize() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT strip_accents('mühleisen') AS stripped, nfc_normalize('é') AS normalized FROM range(1024) r(i)",
        CancellationToken.None);
}
