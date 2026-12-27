// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes one supported top-level Arrow IPC field.</summary>
/// <param name="Name">The field name.</param>
/// <param name="Nullable">Whether the schema permits null values.</param>
/// <param name="ByteWidth">The integer or floating-point byte width, 0 for Boolean, -1 for UTF-8 and -2 for binary.</param>
/// <param name="Signed">Whether an integer field is signed.</param>
/// <param name="Floating">Whether the field holds IEEE 754 floating-point values.</param>
internal readonly record struct ArrowIpcField(string Name, bool Nullable, int ByteWidth, bool Signed, bool Floating)
{
    /// <summary>Byte width marker for bit-packed Boolean values.</summary>
    internal const int BooleanWidth = 0;

    /// <summary>Byte width marker for UTF-8 values with 32-bit offsets.</summary>
    internal const int Utf8Width = -1;

    /// <summary>Byte width marker for binary values with 32-bit offsets.</summary>
    internal const int BinaryWidth = -2;

    /// <summary>Validity, offsets and data buffers of a variable-width field.</summary>
    private const int VariableBuffers = 3;

    /// <summary>Validity and data buffers of a fixed-width field.</summary>
    private const int FixedBuffers = 2;

    /// <summary>Gets the temporal type identifier.</summary>
    internal byte TemporalKind { get; init; }

    /// <summary>Gets the temporal unit.</summary>
    internal short Unit { get; init; }

    /// <summary>Gets the timestamp time zone.</summary>
    internal string? TimeZone { get; init; }

    /// <summary>Gets the dictionary identifier.</summary>
    internal long? DictionaryId { get; init; }

    /// <summary>Gets the dictionary index type.</summary>
    internal int IndexWidth { get; init; }

    /// <summary>Gets whether dictionary indices are signed.</summary>
    internal bool IndexSigned { get; init; }

    /// <summary>Gets the nested layout, or null for a scalar field.</summary>
    internal ArrowChildLayout? Nested { get; init; }

    /// <summary>Gets the number of field nodes consumed by the field.</summary>
    internal int NodeCount => DictionaryId.HasValue ? 1 : Nested?.Nodes ?? 1;

    /// <summary>Gets the logical schema node count, including dictionary value descendants.</summary>
    internal int SchemaNodeCount
    {
        get
        {
            var count = 1;
            if (Nested is { } layout)
            {
                foreach (var child in layout.Children)
                {
                    count += child.SchemaNodeCount;
                }
            }

            return count;
        }
    }

    /// <summary>Gets the number of body buffers the field consumes.</summary>
    internal int BufferCount => DictionaryId.HasValue ? FixedBuffers : Nested?.Buffers ?? ValueBufferCount;

    /// <summary>Gets the number of binary or UTF-8 view fields in this field.</summary>
    internal int ViewCount => DictionaryId.HasValue ? 0 : Nested?.ViewCount ?? (IsView ? 1 : 0);

    /// <summary>Gets the decimal precision, scale and storage width.</summary>
    internal ArrowDecimalType? DecimalType { get; init; }

    /// <summary>Gets the interval unit, or null for other types.</summary>
    internal short? IntervalUnit { get; init; }

    /// <summary>Gets whether the logical value type contains only nulls.</summary>
    internal bool IsNullType { get; init; }

    /// <summary>Gets whether variable-width values use 64-bit offsets.</summary>
    internal bool LargeOffsets { get; init; }

    /// <summary>Gets whether binary or UTF-8 values use the view layout.</summary>
    internal bool IsView { get; init; }

    /// <summary>Gets the fixed binary byte width, or null for other layouts.</summary>
    internal int? FixedBinaryWidth { get; init; }

    /// <summary>Gets the number of buffers used by the logical value layout.</summary>
    private int ValueBufferCount
    {
        get
        {
            if (IsView)
            {
                return FixedBuffers;
            }

            if (IsNullType)
            {
                return 0;
            }

            return UsesVariableBuffers ? VariableBuffers : FixedBuffers;
        }
    }

    /// <summary>Gets whether the logical layout has offsets and a variable value buffer.</summary>
    private bool UsesVariableBuffers => !FixedBinaryWidth.HasValue && ByteWidth is Utf8Width or BinaryWidth;
}
