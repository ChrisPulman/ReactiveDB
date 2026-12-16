// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures Unicode padding, repetition and translation.</summary>
[MemoryDiagnoser]
public class TextPaddingBenchmarks
{
    /// <summary>Transforms text over a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Transform() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT lpad('abc',10,'xy') AS a, rpad('abc',10,'xy') AS b, repeat('abc',3) AS c, translate('abc','ac','xy') AS d FROM range(1024) r(i)",
        CancellationToken.None);
}
