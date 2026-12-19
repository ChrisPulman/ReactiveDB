// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures a bound vertex extraction over an already parsed geometry.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Spatial vertices")]
public class SqlSpatialVerticesBenchmarks
{
    /// <summary>The pre-parsed input line.</summary>
    private static readonly ManagedGeometry Line = WktGeometry.Parse("LINESTRING ZM (1 2 3 4,5 6 7 8)", CancellationToken.None);

    /// <summary>The prebound scalar operation.</summary>
    private readonly Func<int, object?> _point = SqlSpatialVertices.Bind<int>("ST_POINTN", [static _ => Line, static _ => -1])!;

    /// <summary>Extracts and materializes the last point.</summary>
    /// <returns>The extracted point.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? PointN() => _point(0);
}
