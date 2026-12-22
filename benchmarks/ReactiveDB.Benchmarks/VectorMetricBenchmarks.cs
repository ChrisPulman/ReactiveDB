// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures numeric SQL vector metrics over preboxed 128-component lists.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Numeric vector metrics, dimensions=128")]
public class VectorMetricBenchmarks
{
    /// <summary>Number of components in each vector.</summary>
    private const int Dimensions = 128;

    /// <summary>Large finite component whose square exceeds the floating-point range.</summary>
    private const double ExtremeMagnitude = 1E200;

    /// <summary>First ordinary preboxed vector.</summary>
    private object?[] _left = [];

    /// <summary>Second ordinary preboxed vector.</summary>
    private object?[] _right = [];

    /// <summary>Large finite vector used by the distance stability workload.</summary>
    private object?[] _extreme = [];

    /// <summary>Zero vector paired with extreme components.</summary>
    private object?[] _zero = [];

    /// <summary>Allocates and boxes all components outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _left = new object?[Dimensions];
        _right = new object?[Dimensions];
        _extreme = new object?[Dimensions];
        _zero = new object?[Dimensions];
        for (var index = 0; index < Dimensions; index++)
        {
            _left[index] = (double)index;
            _right[index] = (double)(Dimensions - index);
            _extreme[index] = ExtremeMagnitude;
            _zero[index] = 0D;
        }
    }

    /// <summary>Computes Euclidean distance on ordinary SQL numeric list components.</summary>
    /// <returns>Euclidean distance.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Distance() => SqlVector.Distance(_left, _right);

    /// <summary>Computes the inner product on the same ordinary vectors.</summary>
    /// <returns>Inner product.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Dot() => SqlVector.Dot(_left, _right);

    /// <summary>Computes cosine similarity on the same ordinary vectors.</summary>
    /// <returns>Cosine similarity.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Cosine() => SqlVector.Similarity(_left, _right);

    /// <summary>Computes distance for finite components requiring stable magnitude accumulation.</summary>
    /// <returns>Distance of the extreme vector from zero.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double ExtremeDistance() => SqlVector.Distance(_extreme, _zero);
}
