// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binary geometry round trips.</summary>
[MemoryDiagnoser]
public class WkbGeometryBenchmarks
{
    /// <summary>Fixture value 2.</summary>
    private const int Value2 = 2;

    /// <summary>Fixture value 3.</summary>
    private const int Value3 = 3;

    /// <summary>Fixture value 4.</summary>
    private const int Value4 = 4;

    /// <summary>Serializes and parses a measured point.</summary>
    /// <returns>The serialized bytes.</returns>
    [Benchmark]
    public byte[] RoundTrip()
    {
        ManagedGeometry geometry = new(GeometryKind.Point, GeometryDimension.XYZM, [new(1, Value2, Value3, Value4)], []);
        var bytes = WkbGeometry.Write(geometry, true, CancellationToken.None);
        return WkbGeometry.Write(WkbGeometry.Parse(bytes, CancellationToken.None), false, CancellationToken.None);
    }
}
