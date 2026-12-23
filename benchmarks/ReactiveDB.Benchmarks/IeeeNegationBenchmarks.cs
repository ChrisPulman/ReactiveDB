// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares subtraction-based and direct IEEE negation of boxed finite doubles.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("IEEE boxed double negation")]
public class IeeeNegationBenchmarks
{
    /// <summary>Number of nonzero finite operands per invocation.</summary>
    private const int OperandCount = 1024;

    /// <summary>Fractional component ensuring nonintegral DOUBLE inputs.</summary>
    private const double Fraction = 0.125;

    /// <summary>Preboxed operands shared by both measured paths.</summary>
    private object[] _values = [];

    /// <summary>Prepares inputs and verifies ordinary results and signed-zero negation.</summary>
    /// <exception cref="InvalidOperationException">Negation differs from expected numeric or zero-sign behavior.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _values = new object[OperandCount];
        const int alternating = 2;
        for (var index = 0; index < _values.Length; index++)
        {
            var value = index + Fraction;
            _values[index] = index % alternating == 0 ? value : -value;
            if (!Equals(SqlMath.Binary(0, _values[index], "-"), SqlMath.Negate(_values[index])))
            {
                throw new InvalidOperationException("Finite DOUBLE negation results differ.");
            }
        }

        var positive = BitConverter.DoubleToInt64Bits((double)SqlMath.Negate(0D)!);
        var negative = BitConverter.DoubleToInt64Bits((double)SqlMath.Negate(-0D)!);
        if (positive != long.MinValue || negative != 0)
        {
            throw new InvalidOperationException("DOUBLE negation did not reverse the zero sign.");
        }
    }

    /// <summary>Negates each operand using subtraction from integer zero.</summary>
    /// <returns>Checksum consuming every result.</returns>
    [Benchmark(Baseline = true)]
    public double Subtraction()
    {
        var sum = 0D;
        foreach (var value in _values)
        {
            sum += (double)SqlMath.Binary(0, value, "-")!;
        }

        return sum;
    }

    /// <summary>Negates each operand using the direct unary dispatcher.</summary>
    /// <returns>Checksum consuming every result.</returns>
    [Benchmark]
    public double Unary()
    {
        var sum = 0D;
        foreach (var value in _values)
        {
            sum += (double)SqlMath.Negate(value)!;
        }

        return sum;
    }
}
