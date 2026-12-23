// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Filters typed ordinal text lanes without allocating per-row values.</summary>
/// <param name="slot">First text column slot.</param>
/// <param name="other">Second text column slot, or minus one to use the literal.</param>
/// <param name="literal">Bound second operand, or empty for unary functions.</param>
/// <param name="match">Non-null ordinal predicate.</param>
/// <param name="negated">Whether to invert non-null predicate results.</param>
internal sealed class SqlTextSelection(int slot, int other, string literal, Func<string, string, bool> match, bool negated)
{
    /// <summary>Filters candidate positions while preserving their physical order.</summary>
    /// <param name="scan">Current typed batch.</param>
    /// <param name="input">Optional noncontiguous candidate selection.</param>
    /// <param name="destination">Output physical positions.</param>
    /// <param name="token">Cancellation token checked before and between chunks.</param>
    /// <returns>The number of selected positions.</returns>
    internal int Filter(SqlVectorizedScan scan, ReadOnlyMemory<int>? input, int[] destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var left = scan.Texts(slot);
        var right = other < 0 ? default : scan.Texts(other);
        var candidates = input.GetValueOrDefault().Span;
        var length = input.HasValue ? candidates.Length : scan.Count;
        var count = 0;
        for (var index = 0; index < length; index++)
        {
            VectorOperators.CheckChunk(index, token);
            var row = input.HasValue ? candidates[index] : index;
            var second = other < 0 ? literal : right[row];
            if (left[row] is not { } first || second is null || match(first, second) == negated)
            {
                continue;
            }

            destination[count] = row;
            count++;
        }

        return count;
    }
}
