// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Writes nested Arrow field buffers in schema order.</summary>
public static partial class ArrowIpc
{
    /// <summary>Writes a nested field and all its descendants in preorder.</summary>
    /// <param name="values">Snapshotted field values.</param>
    /// <param name="field">Field layout.</param>
    /// <param name="body">Record body.</param>
    /// <param name="buffers">Buffer offset and length pairs.</param>
    /// <param name="nodes">Node length and null count pairs.</param>
    /// <param name="node">Next node ordinal.</param>
    /// <param name="dictionaries">Optional dictionary encoders.</param>
    private static void WriteNested(
        ReadOnlySpan<object?> values,
        in ArrowIpcField field,
        MemoryStream body,
        List<long> buffers,
        long[] nodes,
        ref int node,
        Dictionary<long, DictionaryColumn>? dictionaries = null)
    {
        var ordinal = node;
        node++;
        nodes[ordinal * PairWords] = values.Length;
        var layout = field.Nested!;
        if (layout.Kind == UnionType)
        {
            WriteUnion(values, layout, body, buffers, nodes, ref node, dictionaries);
            return;
        }

        if (layout.Kind == RunEndType)
        {
            WriteRuns(values, layout, body, buffers, nodes, ref node, dictionaries);
            return;
        }

        nodes[(ordinal * PairWords) + 1] = WriteValidity(values, body, buffers, out _);
        if (layout.Kind == StructType)
        {
            WriteStructChildren(values, layout.Children, body, buffers, nodes, ref node, dictionaries);
            return;
        }

        if (layout.Kind == MapType)
        {
            WriteMap(values, layout, body, buffers, nodes, ref node, dictionaries);
            return;
        }

        var flattened = layout.Kind is ListViewType or LargeListViewType
            ? FlattenListView(values, layout, body, buffers)
            : FlattenNestedList(values, layout, body, buffers);
        WriteNestedChild(flattened, layout.Children[0], body, buffers, nodes, ref node, dictionaries);
    }

    /// <summary>Flattens list values and writes their offsets.</summary>
    /// <param name="values">List values.</param>
    /// <param name="layout">List layout.</param>
    /// <param name="body">Record body.</param>
    /// <param name="buffers">Buffer descriptors.</param>
    /// <returns>Flattened child values.</returns>
    /// <exception cref="InvalidDataException">The child length exceeds the batch limit.</exception>
    private static object?[] FlattenNestedList(ReadOnlySpan<object?> values, ArrowChildLayout layout, MemoryStream body, List<long> buffers)
    {
        var count = CountListItems(values, layout);
        var fixedSize = layout.Kind == FixedSizeListType;
        var flattened = new object?[count];
        var position = 0;
        if (fixedSize)
        {
            foreach (var value in values)
            {
                if (value is object?[] items)
                {
                    items.AsSpan().CopyTo(flattened.AsSpan(position, layout.Size));
                }

                position += layout.Size;
            }

            return flattened;
        }

        var offsetWidth = layout.Kind == LargeListType ? sizeof(long) : sizeof(int);
        var offsets = ReserveBuffer(body, buffers, checked((values.Length + 1) * offsetWidth));
        for (var row = 0; row < values.Length; row++)
        {
            if (values[row] is object?[] items)
            {
                items.AsSpan().CopyTo(flattened.AsSpan(position));
                position += items.Length;
            }

            var offset = offsets.Slice((row + 1) * offsetWidth, offsetWidth);
            if (offsetWidth == sizeof(long))
            {
                BinaryPrimitives.WriteInt64LittleEndian(offset, position);
            }
            else
            {
                BinaryPrimitives.WriteInt32LittleEndian(offset, position);
            }
        }

        return flattened;
    }

    /// <summary>Writes all struct child columns.</summary>
    /// <param name="values">Struct values.</param>
    /// <param name="children">Child fields.</param>
    /// <param name="body">Record body.</param>
    /// <param name="buffers">Buffer descriptors.</param>
    /// <param name="nodes">Node descriptors.</param>
    /// <param name="node">Next node ordinal.</param>
    /// <param name="dictionaries">Optional dictionary encoders.</param>
    private static void WriteStructChildren(
        ReadOnlySpan<object?> values,
        ArrowIpcField[] children,
        MemoryStream body,
        List<long> buffers,
        long[] nodes,
        ref int node,
        Dictionary<long, DictionaryColumn>? dictionaries = null)
    {
            foreach (var child in children)
            {
                var column = new object?[values.Length];
                for (var row = 0; row < values.Length; row++)
                {
                    if (values[row] is IReadOnlyDictionary<string, object?> record)
                    {
                        _ = record.TryGetValue(child.Name, out column[row]);
                    }
                }

                WriteNestedChild(column, child, body, buffers, nodes, ref node, dictionaries);
            }
    }

    /// <summary>Writes a child field and advances the node ordinal.</summary>
    /// <param name="values">Flattened child values.</param>
    /// <param name="field">Child field layout.</param>
    /// <param name="body">Record body.</param>
    /// <param name="buffers">Buffer offset and length pairs.</param>
    /// <param name="nodes">Node length and null count pairs.</param>
    /// <param name="node">Next node ordinal.</param>
    /// <param name="dictionaries">Optional dictionary encoders.</param>
    private static void WriteNestedChild(
        ReadOnlySpan<object?> values,
        in ArrowIpcField field,
        MemoryStream body,
        List<long> buffers,
        long[] nodes,
        ref int node,
        Dictionary<long, DictionaryColumn>? dictionaries = null)
    {
        if (field.DictionaryId is long id && dictionaries is not null)
        {
            var offset = node * PairWords;
            node++;
            nodes[offset] = values.Length;
            nodes[offset + 1] = dictionaries[id].Append(values, body, buffers);
            return;
        }

        if (field.Nested is not null)
        {
            WriteNested(values, field, body, buffers, nodes, ref node, dictionaries);
            return;
        }

        var ordinal = node;
        node++;
        nodes[ordinal * PairWords] = values.Length;
        nodes[(ordinal * PairWords) + 1] = WriteColumn(values, ExportType(field), body, buffers, field);
    }

    /// <summary>Checks the flattened length before allocating the child column.</summary>
    /// <param name="values">List slots.</param>
    /// <param name="layout">Parent layout.</param>
    /// <returns>Number of child values.</returns>
    /// <exception cref="InvalidDataException">The child exceeds the batch limit.</exception>
    private static int CountListItems(ReadOnlySpan<object?> values, ArrowChildLayout layout)
    {
        var count = (long)values.Length * layout.Size;
        if (layout.Kind != FixedSizeListType)
        {
            foreach (var value in values)
            {
                if (value is object?[] items)
                {
                    count += items.Length;
                }
            }
        }

        return CheckedChildLength(count);
    }

    /// <summary>Bounds the accumulated child count before allocating columns.</summary>
    /// <param name="count">Total slots across all rows.</param>
    /// <returns>A supported column length.</returns>
    /// <exception cref="InvalidDataException">The count exceeds the supported batch size.</exception>
    private static int CheckedChildLength(long count) =>
        count <= MaximumBatchRows ? (int)count : throw new InvalidDataException("Nested child length exceeds the supported record batch limit.");

    /// <summary>Shared column writer for row batches and managed windows.</summary>
    private sealed partial class WriteOutput
    {
        /// <summary>Counts the physical nodes needed by a record batch.</summary>
        /// <param name="fields">Optional logical schema.</param>
        /// <param name="count">Top-level column count.</param>
        /// <param name="dictionaries">Optional top-level dictionary encoders.</param>
        /// <returns>Total schema nodes.</returns>
        private static int CountNodes(ArrowIpcField[]? fields, int count, DictionaryColumn?[]? dictionaries = null)
        {
            if (fields is not null)
            {
                for (var index = 0; index < fields.Length; index++)
                {
                    if (dictionaries?[index] is null)
                    {
                        count += fields[index].NodeCount - 1;
                    }
                }
            }

            return count;
        }

        /// <summary>Appends a column and its descendants in schema order.</summary>
        /// <param name="index">Root column ordinal.</param>
        /// <param name="values">Visible values.</param>
        /// <param name="body">Payload.</param>
        /// <param name="buffers">Buffer descriptors.</param>
        /// <param name="nodes">Node descriptors.</param>
        /// <param name="node">Next free node ordinal.</param>
        private void AppendNode(int index, ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers, long[] nodes, ref int node)
        {
            if (descriptors is not null && _dictionaries?[index] is null && (descriptors[index].Nested is not null || descriptors[index].DictionaryId.HasValue))
            {
                WriteNestedChild(values, descriptors[index], body, buffers, nodes, ref node, _nestedDictionaryState.Columns);
                return;
            }

            var offset = node * PairWords;
            node++;
            nodes[offset] = values.Length;
            nodes[offset + 1] = AppendColumn(index, values, body, buffers);
        }
    }
}
