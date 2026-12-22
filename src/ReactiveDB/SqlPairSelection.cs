// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares two bound columns without boxing individual lanes.</summary>
/// <param name="left">Left column slot.</param>
/// <param name="right">Right column slot.</param>
/// <param name="comparison">Normalized comparison.</param>
/// <param name="identity">Whether null pairs have two-valued equality.</param>
/// <param name="text">Whether both columns are ordinal text.</param>
/// <param name="leftDouble">Whether the left lane contains a DOUBLE.</param>
/// <param name="rightDouble">Whether the right lane contains a DOUBLE.</param>
internal sealed class SqlPairSelection(int left, int right, VectorComparison comparison, bool identity, bool text, bool leftDouble, bool rightDouble)
{
    /// <summary>Gets a value indicating whether both lanes use ordinary integer comparison.</summary>
    private bool IntegerPair => !identity && !text && !leftDouble && !rightDouble;

    /// <summary>Tests a non-null three-way comparison result.</summary>
    /// <param name="order">Ordering sign.</param>
    /// <param name="comparison">Comparison operation.</param>
    /// <returns>Whether the lane matches.</returns>
    internal static bool Matches(int order, VectorComparison comparison) => comparison switch
    {
        VectorComparison.Equal => order == 0,
        VectorComparison.NotEqual => order != 0,
        VectorComparison.Less => order < 0,
        VectorComparison.LessOrEqual => order <= 0,
        VectorComparison.Greater => order > 0,
        _ => order >= 0,
    };

    /// <summary>Writes matching physical positions in input order.</summary>
    /// <param name="scan">Borrowed typed columns.</param>
    /// <param name="input">Optional candidate positions.</param>
    /// <param name="destination">Selection storage.</param>
    /// <param name="mode">Requested kernel.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Selected row count.</returns>
    internal int Filter(SqlVectorizedScan scan, ReadOnlyMemory<int>? input, Span<int> destination, VectorExecution mode, CancellationToken token)
    {
        if (mode == VectorExecution.Vector && !input.HasValue && IntegerPair)
        {
            return SqlPairSimd.Filter(scan.Integers(left), scan.Integers(right), comparison, destination, token);
        }

        var candidates = input.GetValueOrDefault().Span;
        var length = input.HasValue ? candidates.Length : scan.Count;
        var count = 0;
        for (var index = 0; index < length; index++)
        {
            VectorOperators.CheckChunk(index, token);
            var row = input.HasValue ? candidates[index] : index;
            if (!Accept(scan, row))
            {
                continue;
            }

            destination[count] = row;
            count++;
        }

        return count;
    }

    /// <summary>Resolves null identity before reading either operand as a value.</summary>
    /// <param name="scan">Current batch.</param>
    /// <param name="row">Physical index.</param>
    /// <returns>Whether this position passes.</returns>
    private bool Accept(SqlVectorizedScan scan, int row)
    {
        var a = scan.OrderKey(left, row);
        var b = scan.OrderKey(right, row);
        if (!a.Valid || !b.Valid)
        {
            return identity && ((a.Valid == b.Valid) == (comparison == VectorComparison.Equal));
        }

        var order = text
            ? SqlComparison.CompareText(scan.Texts(left)[row]!, scan.Texts(right)[row]!)
            : Compare(a.Bits, b.Bits);
        return Matches(order, comparison);
    }

    /// <summary>Compares validated lanes in their original domains.</summary>
    /// <param name="a">Raw left bits.</param>
    /// <param name="b">Raw right bits.</param>
    /// <returns>Relative order.</returns>
    private int Compare(long a, long b)
    {
        if (leftDouble)
        {
            var first = BitConverter.Int64BitsToDouble(a);
            return rightDouble ? SqlPairNumber.Compare(first, BitConverter.Int64BitsToDouble(b)) : SqlPairNumber.Compare(first, b);
        }

        return rightDouble ? SqlPairNumber.Compare(a, BitConverter.Int64BitsToDouble(b)) : a.CompareTo(b);
    }
}
