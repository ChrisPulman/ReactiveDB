// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures a point round trip through the bound WKB conversion functions.</summary>
[System.Diagnostics.DebuggerDisplay("WKB point, {_point.Length} bytes")]
[MemoryDiagnoser]
public class SpatialBinaryBenchmarks
{
    /// <summary>Input geometry in WKB form.</summary>
    private readonly byte[] _point = Convert.FromHexString("0101000000000000000000F03F0000000000000040");

    /// <summary>Composed read and write accessors.</summary>
    private readonly Func<byte[], object?> _convert;

    /// <summary>Initializes a new instance of the <see cref="SpatialBinaryBenchmarks"/> class.</summary>
    public SpatialBinaryBenchmarks()
    {
        var read = SqlSpatialBinary.Bind<byte[]>("ST_GEOMFROMWKB", [static row => row])!;
        _convert = SqlSpatialBinary.Bind("ST_ASWKB", [read])!;
    }

    /// <summary>Measures the former per-row input copy using the same bound conversion.</summary>
    /// <returns>Encoded point.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? CopiedInput() => _convert(_point.AsSpan().ToArray());

    /// <summary>Returns the serialized geometry to the benchmark consumer.</summary>
    /// <returns>Encoded point.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? RoundTrip() => _convert(_point);
}
