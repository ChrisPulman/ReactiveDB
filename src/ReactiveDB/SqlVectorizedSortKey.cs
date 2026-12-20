// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A directly read, typed ordering key for vectorized projection.</summary>
/// <param name="Offset">Record value offset.</param>
/// <param name="Kind">Stored column type.</param>
/// <param name="Order">Direction and null placement.</param>
internal readonly record struct SqlVectorizedSortKey(int Offset, SqlVectorizedKind Kind, SqlOrder Order)
{
    /// <summary>Compares stored keys independently of the records' input positions.</summary>
    /// <param name="left">First record.</param>
    /// <param name="right">Second record.</param>
    /// <returns>Relative key ordering, with zero for equal keys.</returns>
    /// <exception cref="InvalidOperationException">The stored kind is unknown.</exception>
    internal int Compare(SqlRecord left, SqlRecord right)
    {
        var first = left.Values[Offset];
        var second = right.Values[Offset];
        if (first is null)
        {
            if (second is null)
            {
                return 0;
            }

            return Order.NullsFirst ? -1 : 1;
        }

        if (second is null)
        {
            return Order.NullsFirst ? 1 : -1;
        }

        if (Order.Descending)
        {
            (first, second) = (second, first);
        }

        return Kind switch
        {
            SqlVectorizedKind.Int32 => ((int)first).CompareTo((int)second),
            SqlVectorizedKind.Int64 => ((long)first).CompareTo((long)second),
            SqlVectorizedKind.Double => SqlVectorizedPlan.CompareDouble((double)first, (double)second),
            SqlVectorizedKind.Text => SqlComparison.CompareText((string)first, (string)second),
            _ => throw new InvalidOperationException("Unsupported vectorized ordering type."),
        };
    }
}
