// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures a materialized bound point distance.</summary>
[System.Diagnostics.DebuggerDisplay("Bound spheroid distance")]
[MemoryDiagnoser]
public class SqlSpheroidBenchmarks
{
    /// <summary>Bound measurement.</summary>
    private readonly Func<int, object?> _distance = SqlSpheroidFunctions.Bind<int>("ST_DISTANCE_SPHEROID", [
        static _ => WktGeometry.Parse("POINT(0 0)", default),
        static _ => WktGeometry.Parse("POINT(1 1)", default)])!;

    /// <summary>Computes and materializes distance.</summary>
    /// <returns>The distance in metres.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? Distance() => _distance(0);
}
