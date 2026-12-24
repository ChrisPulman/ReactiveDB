// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares two-column integer batch differences with nullable tuple row differences.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Two-column integer batch multisets")]
public class IntegerSetWideBenchmarks
{
    /// <summary>Prebuilt left batch input.</summary>
    private IAsyncEnumerable<IntegerSetBatch> _leftBatches = null!;

    /// <summary>Prebuilt right batch input.</summary>
    private IAsyncEnumerable<IntegerSetBatch> _rightBatches = null!;

    /// <summary>Equivalent prebuilt left tuple input.</summary>
    private IAsyncEnumerable<(int? First, int? Second)> _leftRows = null!;

    /// <summary>Equivalent prebuilt right tuple input.</summary>
    private IAsyncEnumerable<(int? First, int? Second)> _rightRows = null!;

    /// <summary>Gets or sets the number of rows in each input.</summary>
    [Params(128, 4097)]
    public int Size { get; set; }

    /// <summary>Creates equivalent inputs containing repeated tuples and independent nullable columns.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int BitsPerWord = 64;
        const int DistinctValues = 17;
        const int SecondColumnMultiplier = 3;
        const int RightOffset = 5;
        const int FirstNullInterval = 7;
        const int SecondNullInterval = 5;
        var leftFirst = new int[Size];
        var leftSecond = new int[Size];
        var rightFirst = new int[Size];
        var rightSecond = new int[Size];
        var firstValidity = new ulong[(Size + BitsPerWord - 1) / BitsPerWord];
        var secondValidity = new ulong[firstValidity.Length];
        var leftRows = new (int? First, int? Second)[Size];
        var rightRows = new (int? First, int? Second)[Size];
        for (var index = 0; index < Size; index++)
        {
            leftFirst[index] = index % DistinctValues;
            leftSecond[index] = (index * SecondColumnMultiplier) % DistinctValues;
            rightFirst[index] = ((index % DistinctValues) + RightOffset) % DistinctValues;
            rightSecond[index] = (((index % DistinctValues) + RightOffset) * SecondColumnMultiplier) % DistinctValues;
            if (index % FirstNullInterval != 0)
            {
                firstValidity[index / BitsPerWord] |= 1UL << (index % BitsPerWord);
                leftRows[index].First = leftFirst[index];
                rightRows[index].First = rightFirst[index];
            }

            if (index % SecondNullInterval == 0)
            {
                continue;
            }

            secondValidity[index / BitsPerWord] |= 1UL << (index % BitsPerWord);
            leftRows[index].Second = leftSecond[index];
            rightRows[index].Second = rightSecond[index];
        }

        IntegerSetBatch[] leftBatches = [new(new IntegerBatch(leftFirst, firstValidity, null), new IntegerBatch(leftSecond, secondValidity, null))];
        IntegerSetBatch[] rightBatches = [new(new IntegerBatch(rightFirst, firstValidity, null), new IntegerBatch(rightSecond, secondValidity, null))];
        _leftBatches = leftBatches.ToAsyncEnumerable();
        _rightBatches = rightBatches.ToAsyncEnumerable();
        _leftRows = leftRows.ToAsyncEnumerable();
        _rightRows = rightRows.ToAsyncEnumerable();
    }

    /// <summary>Counts difference results emitted as two-column integer batches.</summary>
    /// <returns>The number of resulting logical rows.</returns>
    [Benchmark]
    public async ValueTask<int> Batches()
    {
        var count = 0;
        await foreach (var batch in _leftBatches.SetBatchesAsync(_rightBatches, IntegerSetOperation.ExceptAll, CancellationToken.None).ConfigureAwait(false))
        {
            count += batch.Count;
        }

        return count;
    }

    /// <summary>Counts equivalent difference results emitted as nullable tuple rows.</summary>
    /// <returns>The number of resulting rows.</returns>
    [Benchmark(Baseline = true)]
    public async ValueTask<int> Rows()
    {
        var count = 0;
        await foreach (var row in _leftRows.ExceptAll(_rightRows, null, CancellationToken.None).ConfigureAwait(false))
        {
            count++;
        }

        return count;
    }
}
