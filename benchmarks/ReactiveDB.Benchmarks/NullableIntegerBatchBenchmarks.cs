// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Materializes reductions over borrowed nullable selected integers.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Nullable integer batches")]
public class NullableIntegerBatchBenchmarks
{
    /// <summary>Borrowed input batches.</summary>
    private IntegerBatch[] _batches = [];

    /// <summary>Creates masked input with repeated selections.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Length = ushort.MaxValue;
        const int Bits = 64;
        const int Repetitions = 2;
        const ulong AlternatingDivisor = 3;
        var values = new int[Length];
        var selection = new int[Length];
        var mask = new ulong[(Length + Bits - 1) / Bits];
        for (var index = 0; index < Length; index++)
        {
            values[index] = index;
            selection[index] = index / Repetitions;
        }

        Array.Fill(mask, ulong.MaxValue / AlternatingDivisor);
        _batches = [new(values, mask, selection)];
    }

    /// <summary>Reduces all selected valid values.</summary>
    /// <returns>Materialized statistics.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IntegerBatchReduction> Reduce() =>
        _batches.ToAsyncEnumerable().ReduceIntegersAsync(CancellationToken.None);
}
