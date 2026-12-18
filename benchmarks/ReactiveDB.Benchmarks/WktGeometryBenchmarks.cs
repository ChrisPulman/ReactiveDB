// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures mixed geometry text throughput and allocations.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Mixed WKT geometry")]
public class WktGeometryBenchmarks
{
    /// <summary>A mixed surface and position workload.</summary>
    private const string MixedText = "GEOMETRYCOLLECTION (POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (2 2, 3 2, 3 3, 2 2)), MULTIPOINT ((1 2), (3 4), (5 6)), POINT ZM (7 8 9 10))";

    /// <summary>The parsed formatting input.</summary>
    private readonly ManagedGeometry _geometry = WktGeometry.Parse(MixedText, CancellationToken.None);

    /// <summary>Parses mixed polygon and point components.</summary>
    /// <returns>The component count, materializing the parse result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Parse() => WktGeometry.Parse(MixedText, CancellationToken.None).Children.Length;

    /// <summary>Formats mixed polygon and point components.</summary>
    /// <returns>The complete formatted text.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Format() => WktGeometry.Format(_geometry, CancellationToken.None);
}
