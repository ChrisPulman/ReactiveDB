// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Compares complete rows across aligned integer batch streams.</summary>
public static class IntegerSetWideExtensions
{
    /// <summary>Combines rows in logical input order.</summary>
    /// <param name="left">First operand.</param>
    extension(IAsyncEnumerable<IntegerSetBatch> left)
    {
        /// <summary>Applies a set operation to every column, matching nulls by position.</summary>
        /// <param name="right">Second operand, with the same column count.</param>
        /// <param name="operation">Membership and duplicate policy.</param>
        /// <param name="cancellationToken">Enumeration cancellation.</param>
        /// <returns>Owned batches containing the qualifying rows.</returns>
        /// <exception cref="ArgumentNullException">An input stream is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The operation is undefined.</exception>
        /// <exception cref="ArgumentException">During enumeration, a batch is null or changes the column count.</exception>
        public IAsyncEnumerable<IntegerSetBatch> SetBatchesAsync(
            IAsyncEnumerable<IntegerSetBatch> right,
            IntegerSetOperation operation,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(left);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)operation, (uint)IntegerSetOperation.ExceptAll, nameof(operation));
            return Execute(left, right, operation, cancellationToken);
        }
    }

    /// <summary>Indexes the second operand only for intersections and differences.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="operation">Membership rule.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Compact batches of matching rows.</returns>
    private static async IAsyncEnumerable<IntegerSetBatch> Execute(
        IAsyncEnumerable<IntegerSetBatch> left,
        IAsyncEnumerable<IntegerSetBatch> right,
        IntegerSetOperation operation,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var probe = new IntegerSetProbe(operation);
        var union = operation is IntegerSetOperation.Union or IntegerSetOperation.UnionAll;
        if (!union)
        {
            await foreach (var input in right.WithCancellation(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                probe.Bind(input);
                for (var row = 0; row < input.Count; row++)
                {
                    token.ThrowIfCancellationRequested();
                    probe.AddRight(input, row);
                }
            }

            token.ThrowIfCancellationRequested();
        }

        var source = union ? left.Concat(right) : left;
        await foreach (var input in source.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            probe.Bind(input);
            var offset = 0;
            while (offset < input.Count)
            {
                token.ThrowIfCancellationRequested();
                var length = Math.Min(IntegerSetExtensions.Capacity, input.Count - offset);
                if (Select(input, offset, length, probe) is { } output)
                {
                    yield return output;
                }

                offset += length;
            }
        }

        token.ThrowIfCancellationRequested();
    }

    /// <summary>Builds one shared selection bitmap and compacts columns independently.</summary>
    /// <param name="input">Source columns.</param>
    /// <param name="offset">Logical offset.</param>
    /// <param name="length">Rows to inspect.</param>
    /// <param name="probe">Key and membership state.</param>
    /// <returns>Owned output or null for an empty result.</returns>
    private static IntegerSetBatch? Select(IntegerSetBatch input, int offset, int length, IntegerSetProbe probe)
    {
        Span<ulong> bits = stackalloc ulong[IntegerSetExtensions.Capacity / IntegerBatch.BitsPerWord];
        var selected = bits[..(((length - 1) / IntegerBatch.BitsPerWord) + 1)];
        selected.Clear();
        var count = 0;
        for (var row = 0; row < length; row++)
        {
            if (!probe.Accept(input, row + offset))
            {
                continue;
            }

            selected[row / IntegerBatch.BitsPerWord] |= 1UL << (row % IntegerBatch.BitsPerWord);
            count++;
        }

        return count == 0 ? null : new(input, offset, selected, count);
    }
}
