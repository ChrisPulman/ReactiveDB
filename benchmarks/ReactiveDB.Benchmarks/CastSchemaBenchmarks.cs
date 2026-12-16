// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures schema retention without evaluating input rows.</summary>
[MemoryDiagnoser]
public class CastSchemaBenchmarks
{
    /// <summary>Creates an empty table with an explicit decimal type.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> EmptyCast() => new Database().ExecuteSqlAsync(
        "CREATE TABLE amounts AS SELECT CAST(NULL AS DECIMAL(12,4)) AS amount WHERE FALSE",
        CancellationToken.None);
}
