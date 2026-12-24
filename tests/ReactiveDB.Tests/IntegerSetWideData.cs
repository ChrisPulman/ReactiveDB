// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates and decodes two-column batches for set operation tests.</summary>
internal static class IntegerSetWideData
{
    /// <summary>Creates a two-column batch from nullable rows.</summary>
    /// <param name="rows">Logical rows in input order.</param>
    /// <returns>The corresponding two-column batch.</returns>
    internal static IntegerSetBatch Pair(params (int? A, int? B)[] rows)
    {
        var first = new int?[rows.Length];
        var second = new int?[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            first[index] = rows[index].A;
            second[index] = rows[index].B;
        }

        return new(IntegerSetData.Batch(first), IntegerSetData.Batch(second));
    }

    /// <summary>Decodes the two columns of each logical row.</summary>
    /// <param name="source">The batches to decode.</param>
    /// <returns>The decoded rows in stream order.</returns>
    internal static async Task<(int? A, int? B)[]> Read(IAsyncEnumerable<IntegerSetBatch> source)
    {
        var rows = new List<(int? A, int? B)>();
        await foreach (var batch in source)
        {
            var first = await IntegerSetData.Read(new[] { batch[0] }.ToAsyncEnumerable());
            var second = await IntegerSetData.Read(new[] { batch[1] }.ToAsyncEnumerable());
            for (var index = 0; index < batch.Count; index++)
            {
                rows.Add((first[index], second[index]));
            }
        }

        return rows.ToArray();
    }

    /// <summary>Applies a set operation and decodes the resulting rows.</summary>
    /// <param name="operation">The set operation.</param>
    /// <param name="left">Left input batches.</param>
    /// <param name="right">Right input batches.</param>
    /// <returns>The resulting nullable rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<(int? A, int? B)[]> Apply(IntegerSetOperation operation, IntegerSetBatch[] left, IntegerSetBatch[] right) =>
        Read(left.ToAsyncEnumerable().SetBatchesAsync(right.ToAsyncEnumerable(), operation, CancellationToken.None));
}
