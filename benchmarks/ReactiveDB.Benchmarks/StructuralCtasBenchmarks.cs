// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures structural query materialization.</summary>
[MemoryDiagnoser]
public class StructuralCtasBenchmarks
{
    /// <summary>Materializes a structure containing a list.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Materialize() => new Database().ExecuteSqlAsync(
        "CREATE TABLE materialized AS SELECT struct_pack(a := [1,2]) AS v",
        CancellationToken.None);
}
