// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures prebound geometry transformations.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Geometry transformations")]
public class SpatialFlipBenchmarks
{
    /// <summary>The bound operation over a pre-parsed geometry.</summary>
    private readonly Func<object, object?> _operation = CreateOperation();

    /// <summary>Transforms a geometry.</summary>
    /// <returns>The transformed geometry.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? Flip() => _operation(this);

    /// <summary>Creates the prebound operation.</summary>
    /// <returns>The operation.</returns>
    private static Func<object, object?> CreateOperation()
    {
        var geometry = WktGeometry.Parse("LINESTRING ZM (1 2 3 4, 5 6 7 8)", CancellationToken.None);
        return SqlSpatialFlip.Bind<object>("ST_FLIPCOORDINATES", [_ => geometry])!;
    }
}
