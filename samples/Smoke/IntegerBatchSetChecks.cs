// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks nullable integer batch set operations in the Native AOT consumer.</summary>
internal static class IntegerBatchSetChecks
{
    /// <summary>First non-null value.</summary>
    private const int FirstValue = 3;

    /// <summary>Left-only non-null value.</summary>
    private const int SecondValue = 2;

    /// <summary>Right-only non-null value.</summary>
    private const int RightOnlyValue = 9;

    /// <summary>Position of the null in both batches.</summary>
    private const int NullIndex = 1;

    /// <summary>Position of the second non-null input.</summary>
    private const int SecondIndex = 2;

    /// <summary>First and last positions contain values.</summary>
    private const ulong LeftValidity = 0b101;

    /// <summary>Only the second position is null.</summary>
    private const ulong RightValidity = 0b1101;

    /// <summary>Physical left values.</summary>
    private static readonly int[] LeftValues = [FirstValue, 0, SecondValue];

    /// <summary>Physical right values.</summary>
    private static readonly int[] RightValues = [FirstValue, 0, FirstValue, RightOnlyValue];

    /// <summary>Left validity word.</summary>
    private static readonly ulong[] LeftMask = [LeftValidity];

    /// <summary>Right validity word.</summary>
    private static readonly ulong[] RightMask = [RightValidity];

    /// <summary>Logical order on the left.</summary>
    private static readonly int[] Selection = [NullIndex, 0, 0, SecondIndex, NullIndex];

    /// <summary>Selected input repeats the null and the first value.</summary>
    private static readonly IntegerBatch[] Left =
    [
        new(LeftValues, LeftMask, Selection),
    ];

    /// <summary>Full right batch with two occurrences of the first value.</summary>
    private static readonly IntegerBatch[] Right =
    [
        new(RightValues, RightMask, null),
    ];

    /// <summary>Verifies selection order, null equality and duplicate counts.</summary>
    /// <returns>Completion of the batch set checks.</returns>
    /// <exception cref="InvalidOperationException">A result differs from its expected sequence.</exception>
    internal static async Task VerifyAsync()
    {
        var first = Left.ToAsyncEnumerable();
        var second = Right.ToAsyncEnumerable();
        var token = CancellationToken.None;

        await RequireSequenceAsync(first.DistinctBatchesAsync(token), [null, FirstValue, SecondValue]).ConfigureAwait(false);
        await RequireSequenceAsync(first.SetBatchesAsync(second, IntegerSetOperation.Union, token), [null, FirstValue, SecondValue, RightOnlyValue]).ConfigureAwait(false);
        await RequireSequenceAsync(
            first.SetBatchesAsync(second, IntegerSetOperation.UnionAll, token),
            [null, FirstValue, FirstValue, SecondValue, null, FirstValue, null, FirstValue, RightOnlyValue]).ConfigureAwait(false);
        await RequireSequenceAsync(first.SetBatchesAsync(second, IntegerSetOperation.Intersect, token), [null, FirstValue]).ConfigureAwait(false);
        await RequireSequenceAsync(first.SetBatchesAsync(second, IntegerSetOperation.IntersectAll, token), [null, FirstValue, FirstValue]).ConfigureAwait(false);
        await RequireSequenceAsync(first.SetBatchesAsync(second, IntegerSetOperation.Except, token), [SecondValue]).ConfigureAwait(false);
        await RequireSequenceAsync(first.SetBatchesAsync(second, IntegerSetOperation.ExceptAll, token), [SecondValue, null]).ConfigureAwait(false);
    }

    /// <summary>Compares every output lane in order, including validity.</summary>
    /// <param name="batches">Result batches.</param>
    /// <param name="expected">Expected nullable values.</param>
    /// <returns>Completion of the comparison.</returns>
    /// <exception cref="InvalidOperationException">The sequence or output layout is incorrect.</exception>
    private static async Task RequireSequenceAsync(IAsyncEnumerable<IntegerBatch> batches, int?[] expected)
    {
        const int bitsPerWord = 64;
        var actual = new List<int?>();
        await foreach (var batch in batches.ConfigureAwait(false))
        {
            if (batch.Selection is not null)
            {
                throw new InvalidOperationException("Integer set output was not compact.");
            }

            for (var index = 0; index < batch.Count; index++)
            {
                var valid = batch.Validity is not { } mask || (mask.Span[index / bitsPerWord] & (1UL << (index % bitsPerWord))) != 0;
                actual.Add(valid ? batch.Values.Span[index] : null);
            }
        }

        if (!actual.SequenceEqual(expected))
        {
            throw new InvalidOperationException("Integer batch set sequence smoke failed.");
        }
    }
}
