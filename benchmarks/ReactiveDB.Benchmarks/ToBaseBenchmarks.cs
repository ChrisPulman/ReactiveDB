// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures positional integer formatting.</summary>
[MemoryDiagnoser]
public class ToBaseBenchmarks
{
    /// <summary>Materializes converted values for a thousand rows.</summary>
    /// <returns>Inserted count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ConvertValues() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT to_base(i, 16, 8) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
