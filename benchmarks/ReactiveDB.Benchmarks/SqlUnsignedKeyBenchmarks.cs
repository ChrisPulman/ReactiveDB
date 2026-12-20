// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares two already boxed unsigned SQL keys that differ only in their low bit.</summary>
[System.Diagnostics.DebuggerDisplay("SQL unsigned key comparison")]
[MemoryDiagnoser]
public class SqlUnsignedKeyBenchmarks
{
    /// <summary>Left key at the unsigned limit.</summary>
    private static readonly object Left = UInt128.MaxValue;

    /// <summary>Right key immediately below the limit.</summary>
    private static readonly object Right = UInt128.MaxValue - UInt128.One;

    /// <summary>Promotes both arguments before comparison.</summary>
    /// <returns>Relative numeric order.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Promote() => ((BigInteger)(UInt128)Left).CompareTo((BigInteger)(UInt128)Right);

    /// <summary>Uses the SQL comparison dispatch.</summary>
    /// <returns>Relative numeric order.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Compare() => SqlNumericKeys.Compare(Left, Right);
}
