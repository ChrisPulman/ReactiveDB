// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares scalar and vector batch reductions.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Integer batch reductions")]
public class IntegerBatchReductionBenchmarks
{
    /// <summary>Input data.</summary>
    private int[] _values = [];

    /// <summary>Gets or sets the batch size.</summary>
    [Params(byte.MaxValue, ushort.MaxValue)]
    public int Size { get; set; }

    /// <summary>Creates varied integer input.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _values = new int[Size];
        for (var index = 0; index < _values.Length; index++)
        {
            _values[index] = index;
        }
    }

    /// <summary>Reduces a batch using vectors.</summary>
    /// <returns>Materialized statistics.</returns>
    [Benchmark]
    public ValueTask<IntegerBatchReduction> Vectorized()
    {
        ReadOnlyMemory<int>[] batches = [_values];
        return batches.ToAsyncEnumerable().ReduceIntegersAsync(CancellationToken.None);
    }

    /// <summary>Reduces the same data with scalar arithmetic.</summary>
    /// <returns>Materialized statistics.</returns>
    [Benchmark(Baseline = true)]
    public async ValueTask<IntegerBatchReduction> Scalar()
    {
        Int128 sum = 0;
        var minimum = int.MaxValue;
        var maximum = int.MinValue;
        ReadOnlyMemory<int>[] batches = [_values];
        await foreach (var batch in batches.ToAsyncEnumerable().WithCancellation(CancellationToken.None).ConfigureAwait(false))
        {
            long partial = 0;
            foreach (var value in batch.Span)
            {
                CancellationToken.None.ThrowIfCancellationRequested();
                partial += value;
                minimum = Math.Min(minimum, value);
                maximum = Math.Max(maximum, value);
            }

            sum += partial;
        }

        return new(sum, _values.Length, minimum, maximum);
    }
}
