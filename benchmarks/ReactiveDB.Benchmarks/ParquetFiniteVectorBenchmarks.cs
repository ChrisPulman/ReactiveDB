// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures the finite-value check over a materialized vector.</summary>
[System.Diagnostics.DebuggerDisplay("Vector of {_values.Length} floats")]
[MemoryDiagnoser]
public class ParquetFiniteVectorBenchmarks
{
    /// <summary>Embedding width.</summary>
    private const int Width = 768;

    /// <summary>Finite vector logical type.</summary>
    private const int VectorTag = 20;

    /// <summary>Required vector declaration.</summary>
    private readonly ParquetSchemaRow _row = new("v", ["v"], 1, null, null, 0, 1, null, null, null, VectorTag, null) { VectorLength = Width };

    /// <summary>Elements boxed during row materialization.</summary>
    private readonly ImmutableArray<object?> _values;

    /// <summary>Initializes a new instance of the <see cref="ParquetFiniteVectorBenchmarks"/> class.</summary>
    public ParquetFiniteVectorBenchmarks()
    {
        var values = ImmutableArray.CreateBuilder<object?>(Width);
        for (var index = 0; index < Width; index++)
        {
            values.Add((float)index / Width);
        }

        _values = values.MoveToImmutable();
    }

    /// <summary>Checks length, presence and finiteness without converting elements.</summary>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Validate() => ParquetFiniteVectorRows.Validate(_row, _values);
}
