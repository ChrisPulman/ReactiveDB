// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized geometry interchange.</summary>
[MemoryDiagnoser]
public class GeometryGeoJsonCodecBenchmarks
{
    /// <summary>Reads and writes a polygon including an interior ring.</summary>
    /// <returns>The serialized geometry.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string RoundTrip() => GeometryGeoJsonCodec.Serialize(
        GeometryGeoJsonCodec.Parse(
            """{"type":"Polygon","coordinates":[[[0,0],[4,0],[4,4],[0,0]],[[1,1],[2,1],[2,2],[1,1]]]}""",
            CancellationToken.None),
        CancellationToken.None);
}
