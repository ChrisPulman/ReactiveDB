// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Diagnostics;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares building an immutable index using two insertion strategies.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Rows = {_rows.Length}")]
public class InsertBenchmarks
{
    /// <summary>Unique keys and values to insert.</summary>
    private readonly int[] _rows = new int[1_000];

    /// <summary>Populates the input outside the measured operation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = index;
        }
    }

    /// <summary>Creates an index with one immutable operation per row.</summary>
    /// <returns>The completed index.</returns>
    [Benchmark(Baseline = true)]
    public ImmutableDictionary<int, int> RepeatedImmutableAdd()
    {
        var dictionary = ImmutableDictionary<int, int>.Empty;
        foreach (var row in _rows)
        {
            dictionary = dictionary.Add(row, row);
        }

        return dictionary;
    }

    /// <summary>Creates and freezes one mutable builder.</summary>
    /// <returns>The completed index.</returns>
    [Benchmark]
    public ImmutableDictionary<int, int> BuilderInsert()
    {
        var builder = ImmutableDictionary.CreateBuilder<int, int>();
        foreach (var row in _rows)
        {
            builder.Add(row, row);
        }

        return builder.ToImmutable();
    }
}
