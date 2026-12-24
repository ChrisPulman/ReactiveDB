// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A typed ordering key for vectorized projection.</summary>
/// <param name="Offset">Record value offset, or the bitwise complement of the computed value ordinal when negative.</param>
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
            SqlVectorizedKind.Int8 => ((sbyte)first).CompareTo((sbyte)second),
            SqlVectorizedKind.Int16 => ((short)first).CompareTo((short)second),
            SqlVectorizedKind.UInt8 => ((byte)first).CompareTo((byte)second),
            SqlVectorizedKind.UInt16 => ((ushort)first).CompareTo((ushort)second),
            SqlVectorizedKind.UInt32 => ((uint)first).CompareTo((uint)second),
            SqlVectorizedKind.Date or SqlVectorizedKind.Timestamp => SqlTemporalLane.Encode(first).CompareTo(SqlTemporalLane.Encode(second)),
            SqlVectorizedKind.Boolean => ((bool)first).CompareTo((bool)second),
            SqlVectorizedKind.Double => SqlVectorizedPlan.CompareDouble((double)first, (double)second),
            SqlVectorizedKind.Text => SqlComparison.CompareText((string)first, (string)second),
            _ => throw new InvalidOperationException("Unsupported vectorized ordering type."),
        };
    }

    /// <summary>Compares computed integer keys or DOUBLE keys represented by their raw bits.</summary>
    /// <param name="left">First computed value, or null.</param>
    /// <param name="right">Second computed value, or null.</param>
    /// <returns>Relative key ordering, with zero for equal keys.</returns>
    internal int CompareComputed(long? left, long? right)
    {
        if (left is null)
        {
            if (right is null)
            {
                return 0;
            }

            return Order.NullsFirst ? -1 : 1;
        }

        if (right is null)
        {
            return Order.NullsFirst ? 1 : -1;
        }

        if (Order.Descending)
        {
            (left, right) = (right, left);
        }

        return Kind == SqlVectorizedKind.Double
            ? SqlVectorizedPlan.CompareDouble(BitConverter.Int64BitsToDouble(left.Value), BitConverter.Int64BitsToDouble(right.Value))
            : left.Value.CompareTo(right.Value);
    }
}
