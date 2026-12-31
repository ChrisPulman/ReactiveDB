// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Arrow IPC schema writing for scalar and nested fields.</summary>
public static partial class ArrowIpc
{
    /// <summary>The fixed-size list descriptor slot containing its element count.</summary>
    private const int FixedListSizeSlot = 0;

    /// <summary>The map descriptor slot indicating whether keys are sorted.</summary>
    private const int MapKeysSortedSlot = 0;

    /// <summary>Creates one schema field and recursively writes its children.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="valueType">The exported CLR value type.</param>
    /// <param name="field">Original field metadata, or the default for row exports.</param>
    /// <param name="child">Whether parent nulls can introduce child placeholders.</param>
    /// <returns>The field schema table.</returns>
    private static SortedDictionary<int, object> WriteSchemaField(string name, Type valueType, in ArrowIpcField field, bool child)
    {
        if (field.DictionaryId is long id)
        {
            var result = WriteSchemaField(name, valueType, field with { DictionaryId = null }, child);
            var integer = new SortedDictionary<int, object> { [IntBitWidthField] = field.IndexWidth * BitsPerByte, [IntSignedField] = field.IndexSigned };
            result[FieldDictionaryField] = new SortedDictionary<int, object> { [0] = id, [1] = integer };
            return result;
        }

        if (field.Nested is { } nested)
        {
            var children = new SortedDictionary<int, object>[nested.Children.Length];
            for (var index = 0; index < children.Length; index++)
            {
                var descendant = nested.Children[index];
                children[index] = WriteSchemaField(descendant.Name, ExportType(descendant), descendant, nested.Kind != RunEndType || (child && index == RunValueColumn));
            }

            if (nested.Kind == MapType)
            {
                var entries = children[0];
                var entryChildren = (SortedDictionary<int, object>[])entries[FieldChildrenField];
                entries[FieldNullableField] = false;
                entryChildren[0][FieldNullableField] = false;
                entryChildren[1][FieldNullableField] = nested.Children[0].Nested!.Children[1].Nullable;
            }

            return new()
            {
                [FieldNameField] = name,
                [FieldNullableField] = child || field.Nullable,
                [FieldTypeTypeField] = nested.Kind,
                [FieldTypeField] = nested.Kind switch
                {
                    FixedSizeListType => new SortedDictionary<int, object> { [FixedListSizeSlot] = nested.Size },
                    MapType => new SortedDictionary<int, object> { [MapKeysSortedSlot] = nested.KeysSorted },
                    UnionType => new SortedDictionary<int, object> { [0] = (short)nested.Size, [1] = nested.UnionTypeIds },
                    _ => new SortedDictionary<int, object>(),
                },
                [FieldChildrenField] = children,
            };
        }

        return WriteScalarSchemaField(name, valueType, field, child);
    }

    /// <summary>Creates the schema descriptor for one scalar field.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="valueType">The exported CLR value type.</param>
    /// <param name="field">Original field metadata, or the default for row exports.</param>
    /// <param name="child">Whether parent nulls can introduce child placeholders.</param>
    /// <returns>The scalar field schema table.</returns>
    private static SortedDictionary<int, object> WriteScalarSchemaField(string name, Type valueType, in ArrowIpcField field, bool child)
    {
        var (kind, width, signed) = WriteTypes[valueType];
        kind = WriteScalarKind(kind, field);

        var type = kind switch
        {
            DecimalType => new SortedDictionary<int, object> { [0] = field.DecimalType!.Precision, [1] = field.DecimalType.Scale, [DecimalWidthSlot] = field.DecimalType.BitWidth },
            IntervalType => new SortedDictionary<int, object> { [0] = IntervalCode(width) },
            FixedSizeBinaryType => new SortedDictionary<int, object> { [0] = field.FixedBinaryWidth!.Value },
            IntType => new SortedDictionary<int, object> { [IntBitWidthField] = width * BitsPerByte, [IntSignedField] = signed },
            FloatingPointType => new SortedDictionary<int, object> { [FloatingPointPrecisionField] = (short)(BitOperations.Log2((uint)width) - 1) },
            _ => TemporalMetadata(kind),
        };
        if (valueType == typeof(DateTimeOffset))
        {
            type.Add(1, "UTC");
        }

        return new()
        {
            [FieldNameField] = name,
            [FieldNullableField] = child || field.Name is null || field.Nullable || field.DictionaryId.HasValue,
            [FieldTypeTypeField] = kind,
            [FieldTypeField] = type,
            [FieldChildrenField] = Array.Empty<SortedDictionary<int, object>>(),
        };
    }

    /// <summary>Chooses the schema type tag for a scalar field.</summary>
    /// <param name="kind">The default type tag.</param>
    /// <param name="field">The field metadata.</param>
    /// <returns>The schema type tag.</returns>
    private static byte WriteScalarKind(byte kind, in ArrowIpcField field)
    {
        if (field.FixedBinaryWidth.HasValue)
        {
            return FixedSizeBinaryType;
        }

        if (field.IsView)
        {
            return kind == BinaryType ? BinaryViewType : Utf8ViewType;
        }

        if (!field.LargeOffsets)
        {
            return kind;
        }

        return kind == BinaryType ? LargeBinaryType : LargeUtf8Type;
    }
}
