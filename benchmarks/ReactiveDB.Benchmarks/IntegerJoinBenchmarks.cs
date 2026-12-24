// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures asynchronous integer batch joins with unique and repeated keys.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Integer batch joins")]
public class IntegerJoinBenchmarks
{
    /// <summary>Number of lanes in each input and output batch.</summary>
    private const int BatchSize = 256;

    /// <summary>Prepared left input batches.</summary>
    private IntegerBatch[] _left = [];

    /// <summary>Prepared right input batches.</summary>
    private IntegerBatch[] _right = [];

    /// <summary>Gets or sets the number of rows in each input.</summary>
    [Params(1024, 16_384)]
    public int Size { get; set; }

    /// <summary>Gets or sets a value indicating whether each key occurs four times.</summary>
    [Params(false, true)]
    public bool DuplicateKeys { get; set; }

    /// <summary>Gets or sets the join semantics.</summary>
    [Params(IntegerJoinKind.Inner, IntegerJoinKind.Full, IntegerJoinKind.Semi)]
    public IntegerJoinKind Kind { get; set; }

    /// <summary>Prepares inputs with half their distinct keys overlapping.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int duplicateCount = 4;
        const int overlapDivisor = 2;
        var repetitions = DuplicateKeys ? duplicateCount : 1;
        var leftValues = new int[Size];
        var rightValues = new int[Size];
        var offset = Size / repetitions / overlapDivisor;
        for (var index = 0; index < Size; index++)
        {
            leftValues[index] = index / repetitions;
            rightValues[index] = (index / repetitions) + offset;
        }

        _left = CreateBatches(leftValues);
        _right = CreateBatches(rightValues);
    }

    /// <summary>Joins the prepared input streams and consumes every output batch.</summary>
    /// <returns>The number of emitted matches.</returns>
    [Benchmark]
    public async ValueTask<long> Join()
    {
        long count = 0;
        await foreach (var batch in _left.ToAsyncEnumerable()
            .JoinIntegersAsync(_right.ToAsyncEnumerable(), Kind, BatchSize, CancellationToken.None)
            .ConfigureAwait(false))
        {
            count += batch.Length;
        }

        return count;
    }

    /// <summary>Creates borrowed batches over stable input memory.</summary>
    /// <param name="values">The input values.</param>
    /// <returns>The prepared input batches.</returns>
    private static IntegerBatch[] CreateBatches(int[] values)
    {
        var batches = new IntegerBatch[(values.Length + BatchSize - 1) / BatchSize];
        for (var index = 0; index < batches.Length; index++)
        {
            var start = index * BatchSize;
            batches[index] = new(values.AsMemory(start, Math.Min(BatchSize, values.Length - start)), null, null);
        }

        return batches;
    }
}
