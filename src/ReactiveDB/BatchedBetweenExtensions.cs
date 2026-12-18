// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Filters integer batches using vector comparisons.</summary>
public static class BatchedBetweenExtensions
{
    /// <summary>Batch stream operations.</summary>
    /// <param name="source">Source batches.</param>
    extension(IAsyncEnumerable<ReadOnlyMemory<int>> source)
    {
        /// <summary>Retains values inside the inclusive bounds in source order.</summary>
        /// <param name="minimum">Inclusive lower bound.</param>
        /// <param name="maximum">Inclusive upper bound.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Independently owned filtered batches, including empty batches.</returns>
        public IAsyncEnumerable<ReadOnlyMemory<int>> WhereBetween(int minimum, int maximum, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentOutOfRangeException.ThrowIfLessThan(maximum, minimum);
            return Filter(source, minimum, maximum, cancellationToken);
        }
    }

    /// <summary>Enumerates and filters batches.</summary>
    /// <param name="source">Source batches.</param>
    /// <param name="minimum">Lower bound.</param>
    /// <param name="maximum">Upper bound.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Filtered batches.</returns>
    private static async IAsyncEnumerable<ReadOnlyMemory<int>> Filter(
        IAsyncEnumerable<ReadOnlyMemory<int>> source,
        int minimum,
        int maximum,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var iterator = source.GetAsyncEnumerator(cancellationToken);
        await using var cleanup = iterator.ConfigureAwait(false);
        while (await iterator.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return FilterBatch(iterator.Current.Span, minimum, maximum, cancellationToken);
        }
    }

    /// <summary>Copies matching values into fresh storage.</summary>
    /// <param name="values">Input values.</param>
    /// <param name="minimum">Lower bound.</param>
    /// <param name="maximum">Upper bound.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Owned output memory.</returns>
    private static ReadOnlyMemory<int> FilterBatch(ReadOnlySpan<int> values, int minimum, int maximum, CancellationToken cancellationToken)
    {
        var result = new int[CountMatches(values, minimum, maximum, cancellationToken)];
        var count = 0;
        var index = 0;
        var lower = new Vector<int>(minimum);
        var upper = new Vector<int>(maximum);
        for (; index <= values.Length - Vector<int>.Count; index += Vector<int>.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vector = new Vector<int>(values.Slice(index, Vector<int>.Count));
            var matches = Vector.BitwiseAnd(Vector.GreaterThanOrEqual(vector, lower), Vector.LessThanOrEqual(vector, upper));
            if (matches == Vector<int>.Zero)
            {
                continue;
            }

            if (matches == Vector<int>.AllBitsSet)
            {
                vector.CopyTo(result, count);
                count += Vector<int>.Count;
                continue;
            }

            for (var lane = 0; lane < Vector<int>.Count && count < result.Length; lane++)
            {
                result[count] = vector[lane];
                count -= matches[lane];
            }
        }

        for (; index < values.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (values[index] < minimum || values[index] > maximum)
            {
                continue;
            }

            result[count] = values[index];
            count++;
        }

        return result.AsMemory(0, count);
    }

    /// <summary>Counts matching lanes before allocating output.</summary>
    /// <param name="values">Stable input.</param>
    /// <param name="minimum">Lower bound.</param>
    /// <param name="maximum">Upper bound.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Exact match count.</returns>
    private static int CountMatches(ReadOnlySpan<int> values, int minimum, int maximum, CancellationToken cancellationToken)
    {
        var sums = Vector<int>.Zero;
        var lower = new Vector<int>(minimum);
        var upper = new Vector<int>(maximum);
        var index = 0;
        for (; index <= values.Length - Vector<int>.Count; index += Vector<int>.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vector = new Vector<int>(values.Slice(index, Vector<int>.Count));
            sums -= Vector.BitwiseAnd(Vector.GreaterThanOrEqual(vector, lower), Vector.LessThanOrEqual(vector, upper));
        }

        var count = Vector.Sum(sums);
        for (; index < values.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (values[index] < minimum || values[index] > maximum)
            {
                continue;
            }

            count++;
        }

        return count;
    }
}
