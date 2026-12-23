// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares binary and canonical text round trips of one immutable mixed geometry.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Complex geometry storage round trip")]
public class GeometryStorageBenchmarks
{
    /// <summary>Representative collection containing polygon holes, multiple lines and points.</summary>
    private const string Sample = """
        GEOMETRYCOLLECTION (
        POLYGON ((0 0, 12 0, 12 12, 0 12, 0 0), (2 2, 2 4, 4 4, 4 2, 2 2)),
        MULTILINESTRING ((0.125 1.25, 2.5 3.75, 4.125 5.5), (10 10, 11 12, 13 14)),
        MULTIPOINT ((1.125 2.25), (3.5 4.75), (5.125 6.25)))
        """;

    /// <summary>Immutable input prepared outside measurement.</summary>
    private ManagedGeometry _geometry = null!;

    /// <summary>Parses the sample and verifies both storage paths using canonical WKT.</summary>
    /// <exception cref="InvalidOperationException">A storage path changes the geometry.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _geometry = WktGeometry.Parse(Sample, CancellationToken.None);
        var expected = WktGeometry.Format(_geometry, CancellationToken.None);
        if (WktGeometry.Format(BinaryRoundTrip(), CancellationToken.None) != expected
            || WktGeometry.Format(TextRoundTrip(), CancellationToken.None) != expected)
        {
            throw new InvalidOperationException("Geometry storage round trip changed canonical WKT.");
        }
    }

    /// <summary>Writes and parses the binary representation of the immutable input.</summary>
    /// <returns>Decoded geometry.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object Binary() => BinaryRoundTrip();

    /// <summary>Formats and parses the canonical text representation of the immutable input.</summary>
    /// <returns>Decoded geometry.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object Text() => TextRoundTrip();

    /// <summary>Executes the binary storage round trip.</summary>
    /// <returns>Decoded geometry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ManagedGeometry BinaryRoundTrip() =>
        WkbGeometry.Parse(WkbGeometry.Write(_geometry, true, CancellationToken.None), CancellationToken.None);

    /// <summary>Executes the text storage round trip.</summary>
    /// <returns>Decoded geometry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ManagedGeometry TextRoundTrip() =>
        WktGeometry.Parse(WktGeometry.Format(_geometry, CancellationToken.None), CancellationToken.None);
}
