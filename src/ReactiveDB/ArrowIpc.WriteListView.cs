// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Writes Arrow list-view field buffers.</summary>
public static partial class ArrowIpc
{
    /// <summary>Flattens list-view values and writes their offsets and lengths.</summary>
    /// <param name="values">List-view values.</param>
    /// <param name="layout">List-view layout.</param>
    /// <param name="body">Record body.</param>
    /// <param name="buffers">Buffer descriptors.</param>
    /// <returns>Flattened child values.</returns>
    /// <exception cref="InvalidDataException">The child exceeds the batch limit.</exception>
    private static object?[] FlattenListView(ReadOnlySpan<object?> values, ArrowChildLayout layout, MemoryStream body, List<long> buffers)
    {
        var flattened = new object?[CountListItems(values, layout)];
        var width = layout.Kind == LargeListViewType ? sizeof(long) : sizeof(int);
        var bufferSize = checked(values.Length * width);
        var offsetsStart = checked((int)body.Length);
        _ = ReserveBuffer(body, buffers, bufferSize);
        var lengths = ReserveBuffer(body, buffers, bufferSize);
        var offsets = body.GetBuffer().AsSpan(offsetsStart, bufferSize);
        var position = 0;
        for (var row = 0; row < values.Length; row++)
        {
            var items = values[row] as object?[];
            var length = items?.Length ?? 0;
            var offsetSlot = offsets.Slice(row * width, width);
            var lengthSlot = lengths.Slice(row * width, width);
            if (width == sizeof(long))
            {
                BinaryPrimitives.WriteInt64LittleEndian(offsetSlot, position);
                BinaryPrimitives.WriteInt64LittleEndian(lengthSlot, length);
            }
            else
            {
                BinaryPrimitives.WriteInt32LittleEndian(offsetSlot, position);
                BinaryPrimitives.WriteInt32LittleEndian(lengthSlot, length);
            }

            items.AsSpan().CopyTo(flattened.AsSpan(position));
            position += length;
        }

        return flattened;
    }
}
