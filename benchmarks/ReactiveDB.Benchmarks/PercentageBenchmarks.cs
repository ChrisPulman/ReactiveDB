// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures percentage cardinality calculation separately from query buffering.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Percentage row counts")]
public class PercentageBenchmarks
{
    /// <summary>Whole percent for the integer path.</summary>
    private readonly SqlPercentLimit.Percentage _whole = new(50, string.Empty);

    /// <summary>Typical fractional reservoir percentage.</summary>
    private readonly decimal _fraction = 12.5M;

    /// <summary>Decimal boundary at which a rounded intermediate product changes the page size.</summary>
    private readonly SqlPercentLimit.Percentage _boundary = new(33, "333333333333333333333333333");

    /// <summary>Measures the whole percentage path.</summary>
    /// <returns>Truncated page size.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long WholePage() => _whole.Take(int.MaxValue);

    /// <summary>Measures rounding at the half-row boundary.</summary>
    /// <returns>Nearest reservoir size.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int FractionalSample() => SqlPercentage.Count(int.MaxValue, _fraction, true);

    /// <summary>Measures a high-scale percentage without allocating a row buffer.</summary>
    /// <returns>Truncated page size.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long HighPrecisionPage() => _boundary.Take(int.MaxValue);
}
