// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Writes run-end encoded Arrow child buffers.</summary>
public static partial class ArrowIpc
{
    /// <summary>Ordinal of the signed run-end child.</summary>
    private const int RunEndColumn = 0;

    /// <summary>Ordinal of the compact value child.</summary>
    private const int RunValueColumn = 1;

    /// <summary>Writes adjacent equal values as compact runs and signed exclusive ends.</summary>
    /// <param name="values">Expanded logical values.</param>
    /// <param name="layout">Run-end child layout.</param>
    /// <param name="body">Record body.</param>
    /// <param name="buffers">Buffer offset and length pairs.</param>
    /// <param name="nodes">Node length and null count pairs.</param>
    /// <param name="node">Next node ordinal after the parent.</param>
    /// <param name="dictionaries">Optional dictionary encoders.</param>
    /// <exception cref="InvalidDataException">The logical length exceeds the run-end integer range.</exception>
    private static void WriteRuns(
        ReadOnlySpan<object?> values,
        ArrowChildLayout layout,
        MemoryStream body,
        List<long> buffers,
        long[] nodes,
        ref int node,
        Dictionary<long, DictionaryColumn>? dictionaries = null)
    {
        var width = layout.Children[RunEndColumn].ByteWidth;
        if (width == sizeof(short) && values.Length > short.MaxValue)
        {
            throw new InvalidDataException("Run-end length exceeds the signed 16-bit integer range.");
        }

        List<int> ends = [];
        List<object?> compact = [];
        for (var row = 0; row < values.Length; row++)
        {
            var end = row + 1;
            if (end < values.Length && SameRun(values[row], values[end]))
            {
                continue;
            }

            ends.Add(end);
            compact.Add(values[row]);
        }

        var ordinal = node;
        node++;
        nodes[ordinal * PairWords] = ends.Count;
        nodes[(ordinal * PairWords) + 1] = 0;
        _ = ReserveBuffer(body, buffers, 0);
        var data = ReserveBuffer(body, buffers, checked(ends.Count * width));
        for (var run = 0; run < ends.Count; run++)
        {
            var destination = data.Slice(run * width, width);
            if (width == sizeof(short))
            {
                BinaryPrimitives.WriteInt16LittleEndian(destination, (short)ends[run]);
            }
            else if (width == sizeof(int))
            {
                BinaryPrimitives.WriteInt32LittleEndian(destination, ends[run]);
            }
            else
            {
                BinaryPrimitives.WriteInt64LittleEndian(destination, ends[run]);
            }
        }

        WriteNestedChild(CollectionsMarshal.AsSpan(compact), layout.Children[RunValueColumn], body, buffers, nodes, ref node, dictionaries);
    }
}
