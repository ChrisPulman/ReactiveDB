// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares boxed wide-number SQL conversion with direct numeric casts.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Wide numeric conversion, BigInteger={UseBigInteger}")]
public class NumericConversionBenchmarks
{
    /// <summary>Bit position placing the input near the upper end of the 128-bit domain.</summary>
    private const int HighBit = 127;

    /// <summary>Lower set bit that contributes to floating-point rounding.</summary>
    private const int RoundingBit = 74;

    /// <summary>Boxed operand shared by both measured conversion paths.</summary>
    private object _value = null!;

    /// <summary>Gets or sets whether the boxed operand uses BigInteger rather than UInt128.</summary>
    [Params(false, true)]
    public bool UseBigInteger { get; set; }

    /// <summary>Creates the high-precision operand and boxes it outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var number = (BigInteger.One << HighBit) + (BigInteger.One << RoundingBit) + BigInteger.One;
        _value = UseBigInteger ? (object)number : (UInt128)number;
    }

    /// <summary>Unboxes the operand and converts it with the CLR numeric cast.</summary>
    /// <returns>The floating-point approximation.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double DirectCast() => _value is BigInteger big ? (double)big : (double)(UInt128)_value;

    /// <summary>Converts the same boxed operand using the SQL wide-number dispatcher.</summary>
    /// <returns>The floating-point approximation.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double SqlConversion() => SqlWideMath.ToDouble(_value);
}
