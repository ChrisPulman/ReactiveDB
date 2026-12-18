// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Materializes scalar and vector inclusive filters.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Size = {Size}")]
public class BatchedBetweenBenchmarks
{
    /// <summary>Input size.</summary>
    private const int Size = 100_003;

    /// <summary>Inclusive upper bound.</summary>
    private const int Upper = 50_000;

    /// <summary>Input data.</summary>
    private readonly int[] _values = CreateValues();

    /// <summary>Creates deterministic input.</summary>
    /// <returns>Input integers.</returns>
    public static int[] CreateValues()
    {
        var values = new int[Size];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = index;
        }

        return values;
    }

    /// <summary>Materializes scalar results.</summary>
    /// <returns>Matching integers.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<ReadOnlyMemory<int>[]> Scalar() => ScalarBatches(CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes vector batches.</summary>
    /// <returns>Matching batches.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<ReadOnlyMemory<int>[]> Vectorized() =>
        new ReadOnlyMemory<int>[] { _values }.ToAsyncEnumerable().WhereBetween(0, Upper, CancellationToken.None).ToArrayAsync();

    /// <summary>Applies the scalar predicate on the same asynchronous substrate.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Owned scalar batches.</returns>
    private async IAsyncEnumerable<ReadOnlyMemory<int>> ScalarBatches([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var batch in new ReadOnlyMemory<int>[] { _values }.ToAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var result = new int[batch.Length];
            var count = 0;
            foreach (var value in batch.Span)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (value is < 0 or > Upper)
                {
                    continue;
                }

                result[count] = value;
                count++;
            }

            yield return result.AsMemory(0, count);
        }
    }
}
