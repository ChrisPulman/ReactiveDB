// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares sequential and balanced product calculations of extended factorials.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Factorial({Argument})")]
public class SqlExtendedFactorialBenchmarks
{
    /// <summary>The first nontrivial factor in a factorial.</summary>
    private const int FirstFactor = 2;

    /// <summary>The smaller factorial argument.</summary>
    private const int SmallArgument = 128;

    /// <summary>The larger factorial argument.</summary>
    private const int LargeArgument = 2048;

    /// <summary>Gets or sets the factorial argument.</summary>
    [Params(SmallArgument, LargeArgument)]
    public int Argument { get; set; }

    /// <summary>Verifies that both implementations calculate the same result.</summary>
    /// <exception cref="InvalidOperationException">The factorial results differ.</exception>
    [GlobalSetup]
    public void Setup()
    {
        if (SequentialProduct() != BalancedProductTree())
        {
            throw new InvalidOperationException("Factorial implementations produced different results.");
        }
    }

    /// <summary>Calculates the factorial by multiplying successive integers.</summary>
    /// <returns>The factorial of <see cref="Argument"/>.</returns>
    [Benchmark(Baseline = true)]
    public BigInteger SequentialProduct()
    {
        var result = BigInteger.One;
        for (var factor = FirstFactor; factor <= Argument; factor++)
        {
            result *= factor;
        }

        return result;
    }

    /// <summary>Calculates the factorial using the balanced product tree.</summary>
    /// <returns>The factorial of <see cref="Argument"/>.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public BigInteger BalancedProductTree() => SqlExtendedFactorial.Calculate(new(Argument));
}
