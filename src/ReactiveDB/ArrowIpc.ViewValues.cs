// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Validates and materializes Arrow binary and UTF-8 views.</summary>
public static partial class ArrowIpc
{
    /// <summary>Decodes inline and referenced views after validating all visible ranges and allocation bounds.</summary>
    /// <param name="validity">The validity bitmap, or empty for all valid.</param>
    /// <param name="views">The fixed-width view descriptors.</param>
    /// <param name="payloads">The variadic payload buffers.</param>
    /// <param name="rows">The array length.</param>
    /// <param name="field">The field description.</param>
    /// <param name="remaining">Logical view bytes left in the record batch.</param>
    /// <returns>Owned strings or byte arrays with nulls.</returns>
    /// <exception cref="FormatException">A visible view is malformed or contains invalid UTF-8.</exception>
    /// <exception cref="InvalidDataException">The total visible payload exceeds the materialization bound.</exception>
    private static object?[] ReadViewValues(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> views, ReadOnlyMemory<byte>[] payloads, int rows, in ArrowIpcField field, ref long remaining)
    {
        ValidateViewValues(validity, views, payloads, rows, field.Name, ref remaining);
        var values = new object?[rows];
        var text = field.ByteWidth == ArrowIpcField.Utf8Width;
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var view = views.Span.Slice(row * ViewSize, ViewSize);
            values[row] = DecodeVariable(GetViewValueBytes(view, payloads, field.Name), text, field.Name);
        }

        return values;
    }

    /// <summary>Validates visible descriptors and bounds their total bytes before materialization.</summary>
    /// <param name="validity">The validated validity bitmap.</param>
    /// <param name="views">The fixed-width descriptors.</param>
    /// <param name="payloads">The variadic payload buffers.</param>
    /// <param name="rows">The validated array length.</param>
    /// <param name="name">The field name.</param>
    /// <param name="remaining">Logical view bytes left in the record batch.</param>
    /// <exception cref="FormatException">A descriptor or payload range is malformed.</exception>
    /// <exception cref="InvalidDataException">Visible bytes exceed the materialization bound.</exception>
    private static void ValidateViewValues(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> views, ReadOnlyMemory<byte>[] payloads, int rows, string name, ref long remaining)
    {
        if ((long)rows * ViewSize > views.Length)
        {
            throw new FormatException($"Arrow view buffers for field '{name}' are too short.");
        }

        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var view = views.Span.Slice(row * ViewSize, ViewSize);
            var length = GetViewValueBytes(view, payloads, name).Length;
            if (length > remaining)
            {
                throw new InvalidDataException($"Arrow view values for field '{name}' exceed the supported materialization limit.");
            }

            remaining -= length;
        }
    }

    /// <summary>Resolves a visible descriptor to its validated inline or referenced bytes.</summary>
    /// <param name="view">One complete descriptor.</param>
    /// <param name="payloads">The variadic payload buffers.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The bytes referenced by the descriptor.</returns>
    /// <exception cref="FormatException">The length, range or prefix is invalid.</exception>
    private static ReadOnlySpan<byte> GetViewValueBytes(ReadOnlySpan<byte> view, ReadOnlyMemory<byte>[] payloads, string name)
    {
        var length = BinaryPrimitives.ReadInt32LittleEndian(view);
        if (length < 0)
        {
            throw new FormatException($"Arrow view length for field '{name}' is negative.");
        }

        if (length <= InlineViewBytes)
        {
            return view.Slice(sizeof(int), length);
        }

        var bufferIndex = BinaryPrimitives.ReadInt32LittleEndian(view[(sizeof(int) + ViewPrefixSize)..]);
        var offset = BinaryPrimitives.ReadInt32LittleEndian(view[(ViewSize - sizeof(int))..]);
        if ((uint)bufferIndex >= (uint)payloads.Length || offset < 0 || length > payloads[bufferIndex].Length - (long)offset)
        {
            throw new FormatException($"Arrow view range for field '{name}' exceeds its payload buffer.");
        }

        var bytes = payloads[bufferIndex].Span.Slice(offset, length);
        if (!view.Slice(sizeof(int), ViewPrefixSize).SequenceEqual(bytes[..ViewPrefixSize]))
        {
            throw new FormatException($"Arrow view prefix for field '{name}' does not match its payload.");
        }

        return bytes;
    }
}
