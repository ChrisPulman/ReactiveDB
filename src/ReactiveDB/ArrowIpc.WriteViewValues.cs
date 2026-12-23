// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Writes Arrow binary and UTF-8 view buffers.</summary>
public static partial class ArrowIpc
{
    /// <summary>Byte position of the external buffer ordinal within a view.</summary>
    private const int ViewBufferOrdinalOffset = sizeof(int) + ViewPrefixSize;

    /// <summary>Byte position of the external byte offset within a view.</summary>
    private const int ViewExternalOffsetPosition = ViewBufferOrdinalOffset + sizeof(int);

    /// <summary>Writes inline views and one shared external data buffer after validity.</summary>
    /// <param name="values">Validated strings, byte arrays or nulls.</param>
    /// <param name="body">Record message body.</param>
    /// <param name="buffers">Buffer offset and length words.</param>
    /// <exception cref="InvalidDataException">The logical values or body exceed the supported limit.</exception>
    private static void WriteViewValues(ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers)
    {
        var externalSize = CountViewExternalBytes(values);
        var viewsSize = (long)values.Length * ViewSize;
        var paddedViewsSize = (viewsSize + Alignment - 1) & -Alignment;
        var paddedExternalSize = ((long)externalSize + Alignment - 1) & -Alignment;
        if (body.Length + paddedViewsSize + paddedExternalSize > MaximumBodyBytes)
        {
            throw new InvalidDataException("Arrow view buffers exceed the supported message body limit.");
        }

        var required = (int)(body.Length + paddedViewsSize + paddedExternalSize);
        if (body.Capacity < required)
        {
            // Reserve the descriptors and payload together while retaining geometric growth across columns.
            body.Capacity = Math.Min(MaximumBodyBytes, Math.Max(required, body.Capacity + body.Capacity));
        }

        var viewsStart = checked((int)body.Length);
        _ = ReserveBuffer(body, buffers, (int)viewsSize);
        var external = ReserveBuffer(body, buffers, externalSize);
        var views = body.GetBuffer().AsSpan(viewsStart, (int)viewsSize);
        FillViewValues(values, views, external);
    }

    /// <summary>Counts external storage while bounding the total logical byte count.</summary>
    /// <param name="values">Strings, byte arrays or nulls.</param>
    /// <returns>Required external bytes.</returns>
    /// <exception cref="InvalidDataException">Logical bytes exceed the message limit.</exception>
    private static int CountViewExternalBytes(ReadOnlySpan<object?> values)
    {
        var logicalSize = 0L;
        var externalSize = 0;
        foreach (var value in values)
        {
            var length = ViewValueByteCount(value);
            logicalSize += length;
            if (logicalSize > MaximumBodyBytes)
            {
                throw new InvalidDataException("Arrow view values exceed the supported message body limit.");
            }

            if (length > InlineViewBytes)
            {
                externalSize += length;
            }
        }

        return externalSize;
    }

    /// <summary>Populates reserved views and their shared external storage.</summary>
    /// <param name="values">Strings, byte arrays or nulls.</param>
    /// <param name="views">Fixed-size view records.</param>
    /// <param name="external">Shared external value bytes.</param>
    private static void FillViewValues(ReadOnlySpan<object?> values, Span<byte> views, Span<byte> external)
    {
        var position = 0;
        for (var row = 0; row < values.Length; row++)
        {
            var value = values[row];
            var length = ViewValueByteCount(value);
            var view = views.Slice(row * ViewSize, ViewSize);
            BinaryPrimitives.WriteInt32LittleEndian(view, length);
            var destination = length <= InlineViewBytes
                ? view.Slice(sizeof(int), length)
                : external.Slice(position, length);
            if (value is byte[] binary)
            {
                binary.AsSpan().CopyTo(destination);
            }
            else if (value is string text)
            {
                _ = StrictText.GetBytes(text, destination);
            }

            if (length <= InlineViewBytes)
            {
                continue;
            }

            destination[..ViewPrefixSize].CopyTo(view[sizeof(int)..]);
            BinaryPrimitives.WriteInt32LittleEndian(view[ViewBufferOrdinalOffset..], 0);
            BinaryPrimitives.WriteInt32LittleEndian(view[ViewExternalOffsetPosition..], position);
            position += length;
        }
    }

    /// <summary>Gets the physical byte length using strict UTF-8 for text.</summary>
    /// <param name="value">A string, byte array or null.</param>
    /// <returns>Encoded byte length.</returns>
    private static int ViewValueByteCount(object? value) => value switch
    {
        byte[] bytes => bytes.Length,
        string text => StrictText.GetByteCount(text),
        _ => 0,
    };
}
