// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Orders partition positions by cached argument ordering keys.</summary>
/// <typeparam name="T">Source row type.</typeparam>
internal static class SqlWindowSecondary<T>
{
    /// <summary>Builds a stable permutation relative to the partition start.</summary>
    /// <param name="frame">Partition rows and window positions.</param>
    /// <param name="terms">Ordering terms with bound key readers.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Partition-relative positions in argument order.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    internal static int[] Sort(in SqlWindowCall<T>.Frame frame, SqlOrderedValues<T>.Term[] terms, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var count = frame.End - frame.Start;
        var indices = new int[count];
        var keys = new object?[terms.Length][];
        for (var term = 0; term < terms.Length; term++)
        {
            token.ThrowIfCancellationRequested();
            var read = terms[term].Read!;
            keys[term] = new object?[count];
            for (var position = 0; position < count; position++)
            {
                token.ThrowIfCancellationRequested();
                keys[term][position] = terms[term].Order.Validate(read(frame.At(frame.Start + position)));
            }
        }

        for (var position = 0; position < count; position++)
        {
            token.ThrowIfCancellationRequested();
            indices[position] = position;
        }

        AsyncWork.Sort(indices, Compare, token);
        return indices;

        int Compare(int left, int right)
        {
            for (var term = 0; term < terms.Length; term++)
            {
                var comparison = terms[term].Order.Compare(keys[term][left], keys[term][right]);
                if (comparison != 0)
                {
                    return comparison;
                }
            }

            return left.CompareTo(right);
        }
    }
}
