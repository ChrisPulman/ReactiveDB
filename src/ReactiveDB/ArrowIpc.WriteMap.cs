// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Writes Arrow map offsets and entry columns.</summary>
public static partial class ArrowIpc
{
    /// <summary>The key column ordinal within a map entry.</summary>
    private const int MapKeyColumn = 0;

    /// <summary>The value column ordinal within a map entry.</summary>
    private const int MapValueColumn = 1;

    /// <summary>Writes a map's offsets, nonnullable entries, keys and values.</summary>
    /// <param name="values">Snapshotted map values.</param>
    /// <param name="layout">Map field layout.</param>
    /// <param name="body">Record body.</param>
    /// <param name="buffers">Buffer offset and length pairs.</param>
    /// <param name="nodes">Node length and null count pairs.</param>
    /// <param name="node">Next node ordinal.</param>
    /// <param name="dictionaries">Optional dictionary encoders.</param>
    /// <exception cref="InvalidDataException">The entries exceed the batch limit.</exception>
    private static void WriteMap(
        ReadOnlySpan<object?> values,
        ArrowChildLayout layout,
        MemoryStream body,
        List<long> buffers,
        long[] nodes,
        ref int node,
        Dictionary<long, DictionaryColumn>? dictionaries = null)
    {
        var count = 0L;
        foreach (var value in values)
        {
            if (value is KeyValuePair<object, object?>[] entries)
            {
                count += entries.Length;
            }
        }

        var length = CheckedChildLength(count);
        var keys = new object?[length];
        var items = new object?[length];
        var offsets = ReserveBuffer(body, buffers, checked((values.Length + 1) * sizeof(int)));
        var position = 0;
        for (var row = 0; row < values.Length; row++)
        {
            if (values[row] is KeyValuePair<object, object?>[] entries)
            {
                foreach (var entry in entries)
                {
                    keys[position] = entry.Key;
                    items[position] = entry.Value;
                    position++;
                }
            }

            BinaryPrimitives.WriteInt32LittleEndian(offsets.Slice((row + 1) * sizeof(int), sizeof(int)), position);
        }

        var ordinal = node;
        node++;
        nodes[ordinal * PairWords] = count;
        nodes[(ordinal * PairWords) + 1] = 0;
        _ = ReserveBuffer(body, buffers, 0);
        var children = layout.Children[0].Nested!.Children;
        WriteNestedChild(keys, children[MapKeyColumn], body, buffers, nodes, ref node, dictionaries);
        WriteNestedChild(items, children[MapValueColumn], body, buffers, nodes, ref node, dictionaries);
    }
}
