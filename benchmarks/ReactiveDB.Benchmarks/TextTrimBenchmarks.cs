// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures Unicode text trimming.</summary>
[MemoryDiagnoser]
public class TextTrimBenchmarks
{
    /// <summary>Materializes trimmed values over a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Trim() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT ltrim('😀😀abc😀','😀') AS a, rtrim('😀abc😀','😀') AS b, trim('😀abc😀','😀') AS c FROM range(1024) r(i)",
        CancellationToken.None);
}
