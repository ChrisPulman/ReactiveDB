// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Vector comparisons between dense signed integer columns.</summary>
internal static class SqlPairSimd
{
    /// <summary>Writes matching physical rows from equally sized flat columns.</summary>
    /// <param name="left">Left column.</param>
    /// <param name="right">Right column.</param>
    /// <param name="comparison">SQL comparison.</param>
    /// <param name="destination">Storage for selected row indices.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Number of selected rows.</returns>
    internal static int Filter(in VectorColumn<long> left, in VectorColumn<long> right, VectorComparison comparison, Span<int> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var leftValues = left.Values.Span;
        var rightValues = right.Values.Span;
        var leftMask = left.Validity.GetValueOrDefault().Span;
        var rightMask = right.Validity.GetValueOrDefault().Span;
        var written = 0;
        var row = 0;
        for (; row <= left.Length - Vector<long>.Count; row += Vector<long>.Count)
        {
            token.ThrowIfCancellationRequested();
            var leftVector = new Vector<long>(leftValues[row..]);
            var rightVector = new Vector<long>(rightValues[row..]);
            var bits = VectorKernels.Select(Vector.LessThan(leftVector, rightVector), Vector.Equals(leftVector, rightVector), comparison);
            bits &= VectorKernels.LaneValidity(leftMask, row) & VectorKernels.LaneValidity(rightMask, row);
            while (bits != 0)
            {
                destination[written] = row + BitOperations.TrailingZeroCount(bits);
                written++;
                bits &= bits - 1;
            }
        }

        for (; row < left.Length; row++)
        {
            token.ThrowIfCancellationRequested();
            if (!VectorKernels.IsValid(leftMask, row) || !VectorKernels.IsValid(rightMask, row)
                || !SqlPairSelection.Matches(leftValues[row].CompareTo(rightValues[row]), comparison))
            {
                continue;
            }

            destination[written] = row;
            written++;
        }

        return written;
    }
}
