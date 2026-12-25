// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares typed list totals with the general aggregate evaluator using identical numeric inputs.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Numeric list reductions")]
public class TypedListSumBenchmarks
{
    /// <summary>Typed total reader bound once for all input rows.</summary>
    private static readonly Func<object?[], object?> Read = SqlListAggregate.Bind(
        "LIST_SUM",
        [SqlDeclaredReader<object?[]>.Bind(static values => values, "INTEGER[]")])!;

    /// <summary>Input with every fourth element missing.</summary>
    private object?[] _values = [];

    /// <summary>Gets or sets the number of elements per list.</summary>
    [Params(8, 1024)]
    public int Length { get; set; }

    /// <summary>Creates equal input for both reductions and checks results before timing.</summary>
    /// <exception cref="InvalidOperationException">Results disagree.</exception>
    [GlobalSetup]
    public void Setup()
    {
        const int stride = 4;
        _values = new object?[Length];
        for (var index = 0; index < Length; index++)
        {
            _values[index] = index % stride == 0 ? null : index;
        }

        if (!Equals(General(), Typed()))
        {
            throw new InvalidOperationException("Typed and general list totals differ.");
        }
    }

    /// <summary>Uses the general aggregate state.</summary>
    /// <returns>Unconverted total.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? General() => SqlAggregate<object?>.ReduceList(_values, "SUM", static value => value, ",");

    /// <summary>Evaluates the bound shortcut.</summary>
    /// <returns>Unconverted total.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? Typed() => Read(_values);
}
