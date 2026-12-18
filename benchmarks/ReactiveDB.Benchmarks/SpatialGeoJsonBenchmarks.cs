// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized geometry interchange expressions.</summary>
[MemoryDiagnoser]
public class SpatialGeoJsonBenchmarks
{
    /// <summary>Materializes converted geometry fragments.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Convert() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT ST_AsGeoJSON(ST_GeomFromGeoJSON('{\"type\":\"Point\",\"coordinates\":[1,2]}')) AS v FROM range(1024)",
        CancellationToken.None);
}
