// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures Unicode text position projection.</summary>
[MemoryDiagnoser]
public class TextPositionBenchmarks
{
    /// <summary>Materializes 1,024 position results.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Position() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT instr('a😀bc😀def','d') AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
