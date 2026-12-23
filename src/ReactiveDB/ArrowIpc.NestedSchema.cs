// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Arrow IPC nested schema decoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Maximum number of nested containers along any schema path.</summary>
    internal const int MaximumNesting = 32;

    /// <summary>Arrow List union tag.</summary>
    internal const byte ListType = 12;

    /// <summary>Arrow Struct union tag.</summary>
    internal const byte StructType = 13;

    /// <summary>Arrow FixedSizeList union tag.</summary>
    internal const byte FixedSizeListType = 16;

    /// <summary>Arrow Map union tag.</summary>
    internal const byte MapType = 17;

    /// <summary>Arrow ListView union tag.</summary>
    internal const byte ListViewType = 25;

    /// <summary>Arrow LargeListView union tag.</summary>
    internal const byte LargeListViewType = 26;

    /// <summary>Arrow LargeList union tag.</summary>
    internal const byte LargeListType = 21;

    /// <summary>FixedSizeList table element count field.</summary>
    private const int FixedSizeListSizeField = 0;

    /// <summary>Map table sorted keys field.</summary>
    private const int MapKeysSortedField = 0;

    /// <summary>Required number of fields in a map entry.</summary>
    private const int MapEntryFieldCount = 2;

    /// <summary>Identifies supported nested type tags.</summary>
    /// <param name="kind">The Arrow type union tag.</param>
    /// <returns>Whether the type is a supported container.</returns>
    private static bool IsNestedType(byte kind) => kind is ListType or StructType or FixedSizeListType or LargeListType or MapType or ListViewType or LargeListViewType;

    /// <summary>Reads a nested descriptor and its recursively bounded children.</summary>
    /// <param name="field">The field metadata.</param>
    /// <param name="name">The field name.</param>
    /// <param name="kind">The container union tag.</param>
    /// <param name="depth">Number of containing nested fields.</param>
    /// <param name="remainingFields">Remaining schema field budget.</param>
    /// <returns>The nested field descriptor.</returns>
    /// <exception cref="FormatException">The type, child count, size or nesting is invalid.</exception>
    /// <exception cref="NotSupportedException">A dictionary or duplicate struct name is present.</exception>
    private static ArrowIpcField ReadNestedField(ArrowFlatTable field, string name, byte kind, int depth, ref int remainingFields)
    {
        if (depth >= MaximumNesting)
        {
            throw new FormatException("The Arrow schema exceeds the maximum nesting depth.");
        }

        var type = field.ReadTable(FieldTypeField) ?? throw new FormatException($"Missing nested Arrow type for '{name}'.");
        if (field.ReadTable(FieldDictionaryField) is not null)
        {
            throw new NotSupportedException($"Dictionary encoding on nested Arrow field '{name}' is not supported.");
        }

        var size = kind == FixedSizeListType ? type.ReadInt32(FixedSizeListSizeField) : 0;
        if (size < 0)
        {
            throw new FormatException($"Invalid Arrow fixed-size list size for '{name}'.");
        }

        var (start, count) = field.ReadVector(FieldChildrenField, ArrowFlatTable.OffsetSize);
        if ((kind != StructType && count != 1) || count > remainingFields)
        {
            throw new FormatException($"Invalid Arrow child count for '{name}'.");
        }

        remainingFields -= count;
        var children = ReadNestedChildren(field, start, count, kind, depth, ref remainingFields);
        ValidateMapChildren(name, kind, children);
        var layout = new ArrowChildLayout(kind, size, children) { KeysSorted = kind == MapType && type.ReadBool(MapKeysSortedField) };
        return new(name, field.ReadBool(FieldNullableField), 0, false, false) { Nested = layout };
    }

    /// <summary>Validates the entry structure and key field of a map.</summary>
    /// <param name="name">The map field name.</param>
    /// <param name="kind">The container union tag.</param>
    /// <param name="children">The container child descriptors.</param>
    /// <exception cref="FormatException">The map entry or key field is invalid.</exception>
    private static void ValidateMapChildren(string name, byte kind, ArrowIpcField[] children)
    {
        if (kind != MapType)
        {
            return;
        }

        var entry = children[0];
        if (entry.Nullable || entry.Nested is not { Kind: StructType } layout || layout.Children.Length != MapEntryFieldCount)
        {
            throw new FormatException($"Invalid Arrow map entries for '{name}'.");
        }

        var key = layout.Children[0];
        if (key.Nullable || key.IsNullType)
        {
            throw new FormatException($"Invalid Arrow map key for '{name}'.");
        }
    }

    /// <summary>Reads child descriptors and validates struct names.</summary>
    /// <param name="field">The parent field.</param>
    /// <param name="start">The children vector start.</param>
    /// <param name="count">The child count.</param>
    /// <param name="kind">The parent type tag.</param>
    /// <param name="depth">The parent nesting depth.</param>
    /// <param name="remainingFields">The remaining field budget.</param>
    /// <returns>The child descriptors.</returns>
    /// <exception cref="NotSupportedException">Struct field names are duplicated.</exception>
    private static ArrowIpcField[] ReadNestedChildren(ArrowFlatTable field, int start, int count, byte kind, int depth, ref int remainingFields)
    {
        var children = new ArrowIpcField[count];
        var names = kind == StructType ? new HashSet<string>(count, StringComparer.Ordinal) : null;
        for (var index = 0; index < count; index++)
        {
            var child = ReadField(field.ReadVectorTable(start, index), depth + 1, true, ref remainingFields);
            if (names is not null && !names.Add(child.Name))
            {
                throw new NotSupportedException($"Duplicate Arrow field name '{child.Name}' is not supported.");
            }

            children[index] = child;
        }

        return children;
    }
}
