// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures a point round trip through the bound GeoJSON conversion functions.</summary>
[System.Diagnostics.DebuggerDisplay("GeoJSON point, {_point.Length} input units")]
[MemoryDiagnoser]
public class SpatialGeoJsonBenchmarks
{
    /// <summary>Input geometry in GeoJSON form.</summary>
    private readonly string _point = """{"type":"Point","coordinates":[1,2]}""";

    /// <summary>Composed read and write accessors.</summary>
    private readonly Func<string, object?> _convert;

    /// <summary>Initializes a new instance of the <see cref="SpatialGeoJsonBenchmarks"/> class.</summary>
    public SpatialGeoJsonBenchmarks()
    {
        var read = SqlSpatialGeoJson.Bind<string>("ST_GEOMFROMGEOJSON", [static row => row])!;
        _convert = SqlSpatialGeoJson.Bind("ST_ASGEOJSON", [read])!;
    }

    /// <summary>Returns the serialized geometry to the benchmark consumer.</summary>
    /// <returns>Encoded point.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? RoundTrip() => _convert(_point);
}
