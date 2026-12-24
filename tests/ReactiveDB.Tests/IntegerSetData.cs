// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates and decodes integer batches for set operation tests.</summary>
internal static class IntegerSetData
{
    /// <summary>Creates a dense batch with a packed validity mask when needed.</summary>
    /// <param name="values">Logical nullable values.</param>
    /// <returns>The corresponding integer batch.</returns>
    internal static IntegerBatch Batch(params int?[] values)
    {
        var physical = new int[values.Length];
        ulong[]? validity = null;
        for (var index = 0; index < values.Length; index++)
        {
            physical[index] = values[index].GetValueOrDefault();
            if (!values[index].HasValue)
            {
                validity ??= new ulong[(int)(((long)values.Length + IntegerBatch.BitsPerWord - 1) / IntegerBatch.BitsPerWord)];
            }
        }

        if (validity is not null)
        {
            for (var index = 0; index < values.Length; index++)
            {
                if (values[index].HasValue)
                {
                    validity[index / IntegerBatch.BitsPerWord] |= 1UL << (index % IntegerBatch.BitsPerWord);
                }
            }
        }

        return new(physical, validity is null ? (ReadOnlyMemory<ulong>?)null : new ReadOnlyMemory<ulong>(validity), null);
    }

    /// <summary>Decodes logical rows, including selected and null rows.</summary>
    /// <param name="batches">The batches to decode.</param>
    /// <returns>The decoded nullable values.</returns>
    internal static async Task<int?[]> Read(IAsyncEnumerable<IntegerBatch> batches)
    {
        var values = new List<int?>();
        await foreach (var batch in batches)
        {
            for (var index = 0; index < batch.Count; index++)
            {
                var physical = batch.Selection is { } selection ? selection.Span[index] : index;
                var valid = batch.Validity is not { } validity || (validity.Span[physical / IntegerBatch.BitsPerWord] & (1UL << (physical % IntegerBatch.BitsPerWord))) != 0;
                values.Add(valid ? batch.Values.Span[physical] : null);
            }
        }

        return values.ToArray();
    }

    /// <summary>Applies a set operation and decodes the resulting rows.</summary>
    /// <param name="operation">The set operation.</param>
    /// <param name="left">Left input batches.</param>
    /// <param name="right">Right input batches.</param>
    /// <returns>The resulting nullable values.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<int?[]> Apply(IntegerSetOperation operation, IntegerBatch[] left, IntegerBatch[] right) =>
        Read(left.ToAsyncEnumerable().SetBatchesAsync(right.ToAsyncEnumerable(), operation, CancellationToken.None));
}
