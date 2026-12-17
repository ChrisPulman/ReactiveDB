// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures declared reference conversions over generated inputs.</summary>
[MemoryDiagnoser]
public class CastToTypeBenchmarks
{
    /// <summary>Materializes converted integers into a table.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Convert() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT cast_to_type(i, NULL::INTEGER) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
