// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Materializes nested Arrow IPC values into owned managed containers.</summary>
public static partial class ArrowIpc
{
    /// <summary>Validates list bounds before materializing child values.</summary>
    /// <param name="layout">The schema-validated list layout.</param>
    /// <param name="rows">The parent row count.</param>
    /// <param name="offsets">The parent offsets buffer.</param>
    /// <param name="childRows">The validated child row count.</param>
    /// <exception cref="FormatException">A list bound is invalid.</exception>
    private static void ValidateListOffsets(ArrowChildLayout layout, int rows, ReadOnlyMemory<byte> offsets, int childRows)
    {
        if (layout.Kind == FixedSizeListType)
        {
            if ((long)rows * layout.Size != childRows)
            {
                throw new FormatException("Arrow fixed-size list child length is invalid.");
            }

            return;
        }

        if (rows == 0 && offsets.IsEmpty)
        {
            return;
        }

        var large = layout.Kind == LargeListType;
        var width = large ? sizeof(long) : sizeof(int);
        if (((long)rows + 1) * width > offsets.Length)
        {
            throw new FormatException("Arrow list offsets buffer is too short.");
        }

        var previous = 0L;
        for (var index = 0; index <= rows; index++)
        {
            var current = ReadOffset(offsets.Span[(index * width)..], large);
            if (current < previous || current > childRows)
            {
                throw new FormatException("Arrow list offsets are decreasing or exceed the child values.");
            }

            previous = current;
        }
    }

    /// <summary>Reads list rows from validated child values and parent buffers.</summary>
    /// <param name="layout">The list layout.</param>
    /// <param name="rows">The parent row count.</param>
    /// <param name="validity">The validated parent validity bitmap.</param>
    /// <param name="offsets">The list offsets, absent for fixed-size lists.</param>
    /// <param name="child">The materialized child values.</param>
    /// <returns>Owned arrays for present rows and null for absent rows.</returns>
    private static object?[] ReadListValues(ArrowChildLayout layout, int rows, ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> offsets, object?[] child)
    {
        var fixedSize = layout.Kind == FixedSizeListType;
        var large = layout.Kind == LargeListType;
        var offsetWidth = large ? sizeof(long) : sizeof(int);
        var values = new object?[rows];
        if (rows == 0)
        {
            return values;
        }

        var bytes = offsets.Span;
        var start = fixedSize ? 0 : ReadOffset(bytes, large);

        for (var row = 0; row < rows; row++)
        {
            var end = fixedSize ? start + layout.Size : ReadOffset(bytes[((row + 1) * offsetWidth)..], large);

            if (!IsNull(validity.Span, row))
            {
                var items = new object?[(int)(end - start)];
                Array.Copy(child, (int)start, items, 0, items.Length);
                values[row] = items;
            }

            start = end;
        }

        return values;
    }

    /// <summary>Reads struct rows from validated child arrays.</summary>
    /// <param name="layout">The struct layout and named child fields.</param>
    /// <param name="rows">The parent row count.</param>
    /// <param name="validity">The validated parent validity bitmap.</param>
    /// <param name="children">The materialized child arrays in schema order.</param>
    /// <returns>Ordinal dictionaries for present rows and null for absent rows.</returns>
    private static object?[] ReadStructValues(ArrowChildLayout layout, int rows, ReadOnlyMemory<byte> validity, object?[][] children)
    {
        var values = new object?[rows];
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var fields = new Dictionary<string, object?>(children.Length, StringComparer.Ordinal);
            for (var index = 0; index < children.Length; index++)
            {
                fields.Add(layout.Children[index].Name, children[index][row]);
            }

            values[row] = fields;
        }

        return values;
    }
}
