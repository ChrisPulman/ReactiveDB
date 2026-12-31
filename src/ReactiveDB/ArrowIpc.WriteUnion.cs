// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Writes sparse and dense union buffers without parent validity bitmaps.</summary>
public static partial class ArrowIpc
{
    /// <summary>Writes union tags, optional offsets, and child columns.</summary>
    /// <param name="values">Snapshotted tagged values.</param>
    /// <param name="layout">Union schema.</param>
    /// <param name="body">Body bytes.</param>
    /// <param name="buffers">Buffer descriptors.</param>
    /// <param name="nodes">Field nodes.</param>
    /// <param name="node">Next field node.</param>
    /// <param name="dictionaries">Dictionary encoders.</param>
    private static void WriteUnion(
        ReadOnlySpan<object?> values,
        ArrowChildLayout layout,
        MemoryStream body,
        List<long> buffers,
        long[] nodes,
        ref int node,
        Dictionary<long, DictionaryColumn>? dictionaries)
    {
        var tags = new byte[values.Length];
        var offsets = layout.Size == 1 ? new byte[checked(values.Length * sizeof(int))] : [];
        var children = new List<object?>[layout.Children.Length];
        for (var index = 0; index < children.Length; index++)
        {
            children[index] = [];
        }

        for (var row = 0; row < values.Length; row++)
        {
            var union = values[row] is ArrowUnionValue selected ? selected : new ArrowUnionValue(layout.UnionTypeIds[0], null);
            var child = Array.IndexOf(layout.UnionTypeIds, union.TypeId);
            tags[row] = (byte)union.TypeId;
            if (layout.Size == 1)
            {
                BinaryPrimitives.WriteInt32LittleEndian(offsets.AsSpan(row * sizeof(int)), children[child].Count);
                children[child].Add(union.Value);
            }
            else
            {
                AppendSparseUnion(children, child, union.Value);
            }
        }

        tags.CopyTo(ReserveBuffer(body, buffers, tags.Length));
        if (layout.Size == 1)
        {
            offsets.CopyTo(ReserveBuffer(body, buffers, offsets.Length));
        }

        for (var index = 0; index < children.Length; index++)
        {
            WriteNestedChild(children[index].ToArray(), layout.Children[index], body, buffers, nodes, ref node, dictionaries);
        }
    }

    /// <summary>Appends one sparse union row across its child columns.</summary>
    /// <param name="children">Child columns.</param>
    /// <param name="selected">Selected alternative.</param>
    /// <param name="value">Selected payload.</param>
    private static void AppendSparseUnion(List<object?>[] children, int selected, object? value)
    {
        for (var index = 0; index < children.Length; index++)
        {
            children[index].Add(index == selected ? value : null);
        }
    }
}
