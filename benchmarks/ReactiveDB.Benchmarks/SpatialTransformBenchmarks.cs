// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized bound coordinate projection.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Explicit coordinate projection")]
public class SpatialTransformBenchmarks
{
    /// <summary>Bound projection evaluator.</summary>
    private readonly Func<int, object?> _evaluator = SqlSpatialTransform.Bind<int>(
        "ST_TRANSFORM",
        [static _ => WktGeometry.Parse("LINESTRING (0 0,2 49)", default), static _ => "EPSG:4326", static _ => "EPSG:3857"]);

    /// <summary>Materializes projected geometry text.</summary>
    /// <returns>Transformed coordinates.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Transform() => WktGeometry.Format((ManagedGeometry)_evaluator(0)!, default);
}
