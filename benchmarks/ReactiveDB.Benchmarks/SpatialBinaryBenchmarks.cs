// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL binary geometry conversion.</summary>
[MemoryDiagnoser]
public class SpatialBinaryBenchmarks
{
    /// <summary>Materializes binary geometry results.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> ConvertGeometry() =>
        new Database().Current.QuerySql(
            "SELECT ST_AsWKB(ST_GeomFromWKB(unhex('0101000000000000000000F03F0000000000000040'))) AS geometry FROM range(1024)",
            CancellationToken.None).ToArrayAsync().AsTask();
}
