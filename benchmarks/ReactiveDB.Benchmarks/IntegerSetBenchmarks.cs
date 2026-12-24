// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares integer batch multisets with equivalent nullable row multisets.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Integer batch multisets")]
public class IntegerSetBenchmarks
{
    /// <summary>Prebuilt left batch input.</summary>
    private IAsyncEnumerable<IntegerBatch> _leftBatches = null!;

    /// <summary>Prebuilt right batch input.</summary>
    private IAsyncEnumerable<IntegerBatch> _rightBatches = null!;

    /// <summary>Equivalent prebuilt left row input.</summary>
    private IAsyncEnumerable<int?> _leftRows = null!;

    /// <summary>Equivalent prebuilt right row input.</summary>
    private IAsyncEnumerable<int?> _rightRows = null!;

    /// <summary>Gets or sets the number of rows in each input.</summary>
    [Params(128, 4097)]
    public int Size { get; set; }

    /// <summary>Gets or sets a value indicating whether input contains null rows.</summary>
    [Params(false, true)]
    public bool Nullable { get; set; }

    /// <summary>Gets or sets the multiset operation.</summary>
    [Params(IntegerSetOperation.IntersectAll, IntegerSetOperation.ExceptAll)]
    public IntegerSetOperation Operation { get; set; }

    /// <summary>Creates equivalent batch and row inputs with overlapping duplicate values.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int BitsPerWord = 64;
        const int DistinctValues = 97;
        const int RightOffset = 31;
        const int NullInterval = 7;
        var leftValues = new int[Size];
        var rightValues = new int[Size];
        var leftRows = new int?[Size];
        var rightRows = new int?[Size];
        var validity = new ulong[(Size + BitsPerWord - 1) / BitsPerWord];
        for (var index = 0; index < Size; index++)
        {
            leftValues[index] = index % DistinctValues;
            rightValues[index] = (index % DistinctValues) + RightOffset;
            if (Nullable && index % NullInterval == 0)
            {
                continue;
            }

            validity[index / BitsPerWord] |= 1UL << (index % BitsPerWord);
            leftRows[index] = leftValues[index];
            rightRows[index] = rightValues[index];
        }

        var mask = Nullable ? validity : (ReadOnlyMemory<ulong>?)null;
        IntegerBatch[] leftBatches = [new(leftValues, mask, null)];
        IntegerBatch[] rightBatches = [new(rightValues, mask, null)];
        _leftBatches = leftBatches.ToAsyncEnumerable();
        _rightBatches = rightBatches.ToAsyncEnumerable();
        _leftRows = leftRows.ToAsyncEnumerable();
        _rightRows = rightRows.ToAsyncEnumerable();
    }

    /// <summary>Counts multiset results emitted as integer batches.</summary>
    /// <returns>The number of resulting logical rows.</returns>
    [Benchmark]
    public async ValueTask<int> Batches()
    {
        var count = 0;
        await foreach (var batch in _leftBatches.SetBatchesAsync(_rightBatches, Operation, CancellationToken.None).ConfigureAwait(false))
        {
            count += batch.Count;
        }

        return count;
    }

    /// <summary>Counts equivalent multiset results emitted as nullable integer rows.</summary>
    /// <returns>The number of resulting rows.</returns>
    [Benchmark(Baseline = true)]
    public async ValueTask<int> Rows()
    {
        var rows = Operation == IntegerSetOperation.IntersectAll
            ? _leftRows.IntersectAll(_rightRows, null, CancellationToken.None)
            : _leftRows.ExceptAll(_rightRows, null, CancellationToken.None);
        var count = 0;
        await foreach (var row in rows.ConfigureAwait(false))
        {
            count++;
        }

        return count;
    }
}
