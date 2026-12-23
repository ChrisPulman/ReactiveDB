// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Combines streams of nullable integer batches in logical input order.</summary>
public static class IntegerSetExtensions
{
    /// <summary>Maximum logical rows processed per output block.</summary>
    internal const int Capacity = 2048;

    /// <summary>Provides set operations on a left operand.</summary>
    /// <param name="left">First batch sequence.</param>
    extension(IAsyncEnumerable<IntegerBatch> left)
    {
        /// <summary>Returns each value once, preserving the first occurrence of each integer and null.</summary>
        /// <param name="cancellationToken">Enumeration cancellation.</param>
        /// <returns>Compact, independently owned output batches.</returns>
        /// <exception cref="ArgumentNullException">The source is null.</exception>
        public IAsyncEnumerable<IntegerBatch> DistinctBatchesAsync(CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(left);
            return Execute(left, AsyncEnumerable.Empty<IntegerBatch>(), IntegerSetOperation.Union, cancellationToken);
        }

        /// <summary>Combines two inputs, treating nulls as equal and honoring selection order.</summary>
        /// <param name="right">Second batch sequence.</param>
        /// <param name="operation">Combination and duplicate policy.</param>
        /// <param name="cancellationToken">Enumeration cancellation.</param>
        /// <returns>Owned, compact batches of at most 2,048 rows.</returns>
        /// <exception cref="ArgumentNullException">An input is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The operation is undefined.</exception>
        public IAsyncEnumerable<IntegerBatch> SetBatchesAsync(
            IAsyncEnumerable<IntegerBatch> right,
            IntegerSetOperation operation,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(left);
            ArgumentNullException.ThrowIfNull(right);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)operation, (uint)IntegerSetOperation.ExceptAll, nameof(operation));
            return Execute(left, right, operation, cancellationToken);
        }
    }

    /// <summary>Copies only the selected lanes into an exact-size output.</summary>
    /// <param name="input">Borrowed source.</param>
    /// <param name="offset">Logical starting position.</param>
    /// <param name="accepted">Selected lanes relative to the starting position.</param>
    /// <param name="count">Population of the selected lanes.</param>
    /// <returns>Owned values and an optional validity mask.</returns>
    internal static IntegerBatch Compact(in IntegerBatch input, int offset, ReadOnlySpan<ulong> accepted, int count)
    {
        var values = new int[count];
        ulong[]? mask = null;
        var output = 0;
        for (var word = 0; word < accepted.Length; word++)
        {
            var bits = accepted[word];
            while (bits != 0)
            {
                var position = (word * IntegerBatch.BitsPerWord) + System.Numerics.BitOperations.TrailingZeroCount(bits);
                var key = Key(input, offset + position);
                if (key == long.MinValue)
                {
                    if (mask is null)
                    {
                        mask = new ulong[((count - 1) / IntegerBatch.BitsPerWord) + 1];
                        mask.AsSpan().Fill(ulong.MaxValue);
                    }

                    mask[output / IntegerBatch.BitsPerWord] &= ~(1UL << (output % IntegerBatch.BitsPerWord));
                }
                else
                {
                    values[output] = (int)key;
                }

                output++;
                bits &= bits - 1;
            }
        }

        return new(values, mask is null ? (ReadOnlyMemory<ulong>?)null : mask, null);
    }

    /// <summary>Resolves a logical position to an integer or a distinct null sentinel.</summary>
    /// <param name="input">Source batch.</param>
    /// <param name="index">Logical position.</param>
    /// <returns>Comparable key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static long Key(in IntegerBatch input, int index)
    {
        var row = input.Selection is { } selection ? selection.Span[index] : index;
        return input.Validity is { } mask && (mask.Span[row / IntegerBatch.BitsPerWord] & (1UL << (row % IntegerBatch.BitsPerWord))) == 0
            ? long.MinValue
            : input.Values.Span[row];
    }

    /// <summary>Builds the right index when required and streams eligible rows.</summary>
    /// <param name="left">First input.</param>
    /// <param name="right">Second input.</param>
    /// <param name="operation">Set operation.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Selected output blocks.</returns>
    private static async IAsyncEnumerable<IntegerBatch> Execute(
        IAsyncEnumerable<IntegerBatch> left,
        IAsyncEnumerable<IntegerBatch> right,
        IntegerSetOperation operation,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var state = new SetKeyState<long>(operation, null);
        var union = operation is IntegerSetOperation.Union or IntegerSetOperation.UnionAll;
        if (!union)
        {
            await foreach (var input in right.WithCancellation(token).ConfigureAwait(false))
            {
                for (var index = 0; index < input.Count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    state.AddRight(Key(input, index));
                }

                token.ThrowIfCancellationRequested();
            }

            token.ThrowIfCancellationRequested();
        }

        var source = union ? left.Concat(right) : left;
        await foreach (var input in source.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var offset = 0;
            while (offset < input.Count)
            {
                token.ThrowIfCancellationRequested();
                var length = Math.Min(Capacity, input.Count - offset);
                var result = Filter(input, offset, length, state);
                if (result.Count != 0)
                {
                    yield return result;
                }

                offset += length;
            }
        }

        token.ThrowIfCancellationRequested();
    }

    /// <summary>Compacts a logical block into independently owned storage.</summary>
    /// <param name="input">Source batch.</param>
    /// <param name="offset">Logical start.</param>
    /// <param name="length">Logical count.</param>
    /// <param name="state">Operation state.</param>
    /// <returns>Compacted output.</returns>
    private static IntegerBatch Filter(in IntegerBatch input, int offset, int length, SetKeyState<long> state)
    {
        Span<ulong> accepted = stackalloc ulong[Capacity / IntegerBatch.BitsPerWord];
        accepted.Clear();
        var count = 0;
        for (var index = offset; index < offset + length; index++)
        {
            var key = Key(input, index);
            if (!state.Accept(key))
            {
                continue;
            }

            var position = index - offset;
            accepted[position / IntegerBatch.BitsPerWord] |= 1UL << (position % IntegerBatch.BitsPerWord);
            count++;
        }

        return count == 0 ? default : Compact(input, offset, accepted[..(((length - 1) / IntegerBatch.BitsPerWord) + 1)], count);
    }
}
