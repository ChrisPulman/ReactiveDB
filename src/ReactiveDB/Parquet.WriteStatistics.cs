// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Writes exact statistics for flat unannotated signed integer columns.</summary>
public static partial class Parquet
{
    /// <summary>Checks whether a leaf uses the supported signed integer statistics domain.</summary>
    /// <param name="leaf">Physical leaf.</param>
    /// <returns>Whether exact signed bounds can be written.</returns>
    private static bool WriteSignedLeaf(WriteLeaf leaf) =>
        leaf.Path.Length == 1 && leaf.Field.Kind == ParquetFieldKind.Scalar
        && (leaf.Field.ClrType == typeof(int) || leaf.Field.ClrType == typeof(long));

    /// <summary>Appends modern exact bounds and null counts before the buffered leaf is cleared.</summary>
    /// <param name="metadata">Column metadata.</param>
    /// <param name="leaf">Buffered scalar values.</param>
    private static void WriteSignedStatistics(WriteCompact metadata, WriteLeaf leaf)
    {
        if (!WriteSignedLeaf(leaf))
        {
            return;
        }

        const int nullCountField = 3;
        const int maximumField = 5;
        const int minimumField = 6;
        const int maximumExactField = 7;
        const int minimumExactField = 8;
        var statistics = new WriteCompact();
        statistics.Int(nullCountField, leaf.Definitions.Count - leaf.Values.Count, true);
        if (leaf.Values.Count != 0)
        {
            var minimum = long.MaxValue;
            var maximum = long.MinValue;
            foreach (var value in leaf.Values)
            {
                var number = value is int integer ? integer : (long)value;
                minimum = Math.Min(minimum, number);
                maximum = Math.Max(maximum, number);
            }

            var narrow = leaf.Field.ClrType == typeof(int);
            statistics.Bytes(maximumField, WriteSignedBound(maximum, narrow));
            statistics.Bytes(minimumField, WriteSignedBound(minimum, narrow));
            statistics.Bool(maximumExactField, true);
            statistics.Bool(minimumExactField, true);
        }

        metadata.Struct(ColumnStatisticsField, statistics.Finish());
    }

    /// <summary>Encodes an integer bound using its physical little-endian PLAIN width.</summary>
    /// <param name="value">Exact signed bound.</param>
    /// <param name="narrow">Whether the physical type is INT32.</param>
    /// <returns>Owned bound bytes.</returns>
    private static byte[] WriteSignedBound(long value, bool narrow)
    {
        var bytes = new byte[narrow ? sizeof(int) : sizeof(long)];
        if (narrow)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes, (int)value);
        }
        else
        {
            BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        }

        return bytes;
    }

    /// <summary>Declares schema-defined ordering when signed scalar statistics are present.</summary>
    /// <param name="footer">File metadata.</param>
    /// <param name="leaves">All leaves in schema order.</param>
    private static void WriteSignedColumnOrders(WriteCompact footer, WriteLeaf[] leaves)
    {
        if (!Array.Exists(leaves, WriteSignedLeaf))
        {
            return;
        }

        const int columnOrdersField = 7;
        var order = new WriteCompact();
        order.Struct(1, [0]);
        var encoded = order.Finish();
        var orders = new List<byte[]>(leaves.Length);
        for (var index = 0; index < leaves.Length; index++)
        {
            orders.Add(encoded);
        }

        footer.List(columnOrdersField, WriteValue12, orders);
    }
}
