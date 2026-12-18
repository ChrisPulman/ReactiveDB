// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures JSON delta projection across a range.</summary>
[MemoryDiagnoser]
public class JsonDeltaBenchmarks
{
    /// <summary>Projects a fixed timestamp.</summary>
    /// <returns>Rows materialized.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Merge() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT json_deep_merge('{}', '{}') AS result FROM range(1024)",
        CancellationToken.None);

    /// <summary>Projects a shared timestamp.</summary>
    /// <returns>Rows materialized.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Difference() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT json_merge_patch_diff('{}', '{}') AS result FROM range(1024)",
        CancellationToken.None);
}
