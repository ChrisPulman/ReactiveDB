// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Arrow union metadata and owned values.</summary>
public static partial class ArrowIpc
{
    /// <summary>Number of nonnegative signed-byte type identifiers.</summary>
    internal const int UnionTypeIdCount = 128;

    /// <summary>Checks the union's parent node and buffer lengths.</summary>
    /// <param name="mode">Union mode.</param>
    /// <param name="rows">Parent length.</param>
    /// <param name="nulls">Parent null count.</param>
    /// <param name="tags">Tag buffer bytes.</param>
    /// <param name="offsets">Offset buffer bytes.</param>
    /// <exception cref="FormatException">The buffers or null count are invalid.</exception>
    private static void ValidateUnionBuffers(int mode, int rows, long nulls, int tags, int offsets)
    {
        if (nulls != 0 || tags < rows || (mode == 1 && (long)rows * sizeof(int) > offsets))
        {
            throw new FormatException("Invalid Arrow union buffers or parent null count.");
        }
    }

    /// <summary>Selects checked child payloads from decoded union children.</summary>
    /// <param name="layout">Union descriptor.</param>
    /// <param name="rows">Parent length.</param>
    /// <param name="tags">Type code bytes.</param>
    /// <param name="offsets">Optional offsets.</param>
    /// <param name="children">Decoded child columns.</param>
    /// <param name="remaining">Remaining copy allowance.</param>
    /// <returns>Tagged values.</returns>
    /// <exception cref="FormatException">A tag or offset is invalid.</exception>
    private static object?[] SelectUnionValues(ArrowChildLayout layout, int rows, ReadOnlyMemory<byte> tags, ReadOnlyMemory<byte> offsets, object?[][] children, ref long remaining)
    {
        var result = new object?[rows];
        for (var row = 0; row < rows; row++)
        {
            var id = tags.Span[row];
            var child = Array.IndexOf(layout.UnionTypeIds, (int)id);
            var offset = layout.Size == 1 ? BinaryPrimitives.ReadInt32LittleEndian(offsets.Span[(row * sizeof(int))..]) : row;
            if (child < 0 || offset < 0 || offset >= children[child].Length)
            {
                throw new FormatException("Arrow union type code or child offset is invalid.");
            }

            result[row] = new ArrowUnionValue(id, CopyNested(children[child][offset], ref remaining));
        }

        return result;
    }

    /// <summary>Reads unique type codes, defaulting omitted codes to child ordinals.</summary>
    /// <param name="type">Union type metadata.</param>
    /// <param name="count">Child count.</param>
    /// <param name="mode">Sparse zero or dense one.</param>
    /// <returns>Validated type codes.</returns>
    /// <exception cref="FormatException">The mode or codes are invalid.</exception>
    private static int[] ReadUnionTypeIds(ArrowFlatTable type, int count, int mode)
    {
        var (start, length) = type.ReadVector(1, sizeof(int));
        if (mode is not (0 or 1) || (start >= 0 && length != count))
        {
            throw new FormatException("Invalid Arrow union mode or type-code count.");
        }

        var result = new int[count];
        var seen = new HashSet<int>();
        for (var index = 0; index < count; index++)
        {
            var id = start < 0 ? index : BinaryPrimitives.ReadInt32LittleEndian(type.Buffer.AsSpan(start + (index * sizeof(int)), sizeof(int)));
            if (id is < 0 or >= UnionTypeIdCount || !seen.Add(id))
            {
                throw new FormatException("Invalid or duplicate Arrow union type code.");
            }

            result[index] = id;
        }

        return result;
    }

    /// <summary>Snapshots a union's selected alternative.</summary>
    /// <param name="value">Tagged input value.</param>
    /// <param name="layout">Union descriptor.</param>
    /// <returns>Owned tagged value.</returns>
    /// <exception cref="ArgumentException">The tag or payload is invalid.</exception>
    private static ArrowUnionValue SnapshotUnion(object value, ArrowChildLayout layout)
    {
        if (value is not ArrowUnionValue union)
        {
            throw new ArgumentException(NestedSchemaMismatch, nameof(value));
        }

        var index = Array.IndexOf(layout.UnionTypeIds, union.TypeId);
        if (index < 0)
        {
            throw new ArgumentException("The union type code is absent from its schema.", nameof(value));
        }

        var child = layout.Children[index];
        return union with { Value = SnapshotValue(union.Value, ExportType(child), child) };
    }
}
