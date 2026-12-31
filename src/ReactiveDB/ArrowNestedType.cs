// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Describes an immutable scalar, list, or struct Arrow schema type.</summary>
[DebuggerDisplay("Field = {Field}")]
public sealed class ArrowNestedType
{
    /// <summary>The number of bits in a byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The width in bits of a short run end.</summary>
    private const int ShortRunEndBitWidth = sizeof(short) * BitsPerByte;

    /// <summary>The default width in bits of a run end.</summary>
    private const int DefaultRunEndBitWidth = sizeof(int) * BitsPerByte;

    /// <summary>The width in bits of a long run end.</summary>
    private const int LongRunEndBitWidth = sizeof(long) * BitsPerByte;

    /// <summary>Initializes a new instance of the <see cref="ArrowNestedType"/> class.</summary>
    /// <param name="field">The validated field descriptor.</param>
    private ArrowNestedType(in ArrowIpcField field) => Field = field;

    /// <summary>Gets the internal immutable schema descriptor.</summary>
    internal ArrowIpcField Field { get; }

    /// <summary>Creates a supported scalar type.</summary>
    /// <param name="type">The exact CLR scalar type.</param>
    /// <returns>The scalar descriptor.</returns>
    /// <exception cref="ArgumentNullException">The type is null.</exception>
    /// <exception cref="ArgumentException">The type is unsupported or requires decimal metadata.</exception>
    public static ArrowNestedType Scalar(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return new(ArrowIpc.NestedLeaf(type));
    }

    /// <summary>Creates a binary view scalar type.</summary>
    /// <returns>The binary view descriptor.</returns>
    public static ArrowNestedType BinaryView() => new(ArrowIpc.NestedLeaf(typeof(byte[])) with { IsView = true });

    /// <summary>Creates a UTF-8 view scalar type.</summary>
    /// <returns>The UTF-8 view descriptor.</returns>
    public static ArrowNestedType Utf8View() => new(ArrowIpc.NestedLeaf(typeof(string)) with { IsView = true });

    /// <summary>Creates a sparse union with child type codes assigned in enumeration order from zero.</summary>
    /// <param name="fields">Named alternatives in type-code order.</param>
    /// <returns>The union descriptor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ArrowNestedType SparseUnion(IReadOnlyDictionary<string, ArrowNestedType> fields) => CreateUnion(fields, 0);

    /// <summary>Creates a dense union with child type codes assigned in enumeration order from zero.</summary>
    /// <param name="fields">Named alternatives in type-code order.</param>
    /// <returns>The union descriptor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ArrowNestedType DenseUnion(IReadOnlyDictionary<string, ArrowNestedType> fields) => CreateUnion(fields, 1);

    /// <summary>Creates a dictionary encoding for scalar or nested values.</summary>
    /// <param name="value">The dictionary value type, which may itself contain dictionary fields.</param>
    /// <param name="id">The dictionary identifier, shared only by compatible value types.</param>
    /// <param name="indexBitWidth">The signed index width: 8, 16, or 32 bits.</param>
    /// <returns>The dictionary encoded descriptor.</returns>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value already has a dictionary encoding.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The index width is unsupported.</exception>
    public static ArrowNestedType Dictionary(ArrowNestedType value, long id, int indexBitWidth)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (indexBitWidth is not (BitsPerByte or ShortRunEndBitWidth or DefaultRunEndBitWidth))
        {
            throw new ArgumentOutOfRangeException(nameof(indexBitWidth));
        }

        if (value.Field.DictionaryId.HasValue)
        {
            throw new ArgumentException("The value already has a dictionary encoding.", nameof(value));
        }

        return new(value.Field with { DictionaryId = id, IndexWidth = indexBitWidth / BitsPerByte, IndexSigned = true });
    }

    /// <summary>Creates a dictionary encoding with signed 32-bit indices.</summary>
    /// <param name="value">The dictionary value type.</param>
    /// <param name="id">The dictionary identifier.</param>
    /// <returns>The dictionary encoded descriptor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ArrowNestedType Dictionary(ArrowNestedType value, long id) => Dictionary(value, id, DefaultRunEndBitWidth);

    /// <summary>Creates a decimal type with explicit precision, scale, and storage width.</summary>
    /// <param name="type">The decimal metadata.</param>
    /// <returns>The decimal descriptor.</returns>
    public static ArrowNestedType Decimal(ArrowDecimalType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return new(new(string.Empty, true, type.BitWidth / BitsPerByte, true, false) { DecimalType = type });
    }

    /// <summary>Creates a list with 32-bit offsets and nullable elements.</summary>
    /// <param name="element">The element type.</param>
    /// <returns>The list descriptor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ArrowNestedType List(ArrowNestedType element) => CreateList(element, ArrowIpc.ListType, 0);

    /// <summary>Creates a list with 64-bit offsets and nullable elements.</summary>
    /// <param name="element">The element type.</param>
    /// <returns>The list descriptor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ArrowNestedType LargeList(ArrowNestedType element) => CreateList(element, ArrowIpc.LargeListType, 0);

    /// <summary>Creates a list view with 32-bit offsets and nullable elements.</summary>
    /// <param name="element">The element type.</param>
    /// <returns>The list view descriptor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ArrowNestedType ListView(ArrowNestedType element) => CreateList(element, ArrowIpc.ListViewType, 0);

    /// <summary>Creates a list view with 64-bit offsets and nullable elements.</summary>
    /// <param name="element">The element type.</param>
    /// <returns>The list view descriptor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ArrowNestedType LargeListView(ArrowNestedType element) => CreateList(element, ArrowIpc.LargeListViewType, 0);

    /// <summary>Creates a run-end encoded type with signed 32-bit run ends.</summary>
    /// <param name="value">The encoded value type.</param>
    /// <returns>The run-end encoded descriptor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ArrowNestedType RunEndEncoded(ArrowNestedType value) => RunEndEncoded(value, DefaultRunEndBitWidth);

    /// <summary>Creates a run-end encoded type with nullable values.</summary>
    /// <param name="value">The encoded value type.</param>
    /// <param name="runEndBitWidth">The signed run-end integer width: 16, 32, or 64 bits.</param>
    /// <returns>The run-end encoded descriptor.</returns>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The run-end width is unsupported.</exception>
    /// <exception cref="ArgumentException">The schema bounds are exceeded.</exception>
    public static ArrowNestedType RunEndEncoded(ArrowNestedType value, int runEndBitWidth)
    {
        ArgumentNullException.ThrowIfNull(value);
        var runEndType = runEndBitWidth switch
        {
            ShortRunEndBitWidth => typeof(short),
            DefaultRunEndBitWidth => typeof(int),
            LongRunEndBitWidth => typeof(long),
            _ => throw new ArgumentOutOfRangeException(nameof(runEndBitWidth)),
        };

        return Create(
            ArrowIpc.RunEndType,
            0,
            [
                ArrowIpc.NestedLeaf(runEndType) with { Name = "run_ends", Nullable = false },
                value.Field with { Name = "values", Nullable = true },
            ]);
    }

    /// <summary>Creates a map with nonnullable keys and nullable values.</summary>
    /// <param name="key">The key type.</param>
    /// <param name="value">The value type.</param>
    /// <returns>The map descriptor.</returns>
    /// <exception cref="ArgumentNullException">The key or value is null.</exception>
    /// <exception cref="ArgumentException">The key is a null type or schema bounds are exceeded.</exception>
    public static ArrowNestedType Map(ArrowNestedType key, ArrowNestedType value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        if (key.Field.IsNullType)
        {
            throw new ArgumentException("A map key cannot have the null type.", nameof(key));
        }

        var entries = Create(
            ArrowIpc.StructType,
            0,
            [
                key.Field with { Name = "key", Nullable = false },
                value.Field with { Name = "value", Nullable = true },
            ]);
        return Create(ArrowIpc.MapType, 0, [entries.Field with { Name = "entries", Nullable = false }]);
    }

    /// <summary>Creates a list with a fixed number of nullable elements per row.</summary>
    /// <param name="element">The element type.</param>
    /// <param name="size">The nonnegative number of elements per row.</param>
    /// <returns>The list descriptor.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The size is negative.</exception>
    public static ArrowNestedType FixedSizeList(ArrowNestedType element, int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        return CreateList(element, ArrowIpc.FixedSizeListType, size);
    }

    /// <summary>Creates a struct whose named children are nullable and preserve enumeration order.</summary>
    /// <param name="fields">The child names and types.</param>
    /// <returns>The struct descriptor.</returns>
    /// <exception cref="ArgumentException">A child name or type is null, or schema bounds are exceeded.</exception>
    public static ArrowNestedType Struct(IReadOnlyDictionary<string, ArrowNestedType> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count >= ArrowIpc.MaximumFields)
        {
            throw new ArgumentException("The nested schema exceeds the field limit.", nameof(fields));
        }

        var children = new ArrowIpcField[fields.Count];
        var index = 0;
        foreach (var (name, type) in fields)
        {
            if (name is null || type is null)
            {
                throw new ArgumentException("Struct child names and types cannot be null.", nameof(fields));
            }

            children[index] = type.Field with { Name = name, Nullable = true };
            index++;
        }

        return Create(ArrowIpc.StructType, 0, children);
    }

    /// <summary>Builds a bounded union descriptor.</summary>
    /// <param name="fields">Named alternatives.</param>
    /// <param name="mode">Sparse zero or dense one.</param>
    /// <returns>The descriptor.</returns>
    /// <exception cref="ArgumentException">The alternative count is invalid.</exception>
    private static ArrowNestedType CreateUnion(IReadOnlyDictionary<string, ArrowNestedType> fields, int mode)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count is <= 0 or > ArrowIpc.UnionTypeIdCount)
        {
            throw new ArgumentException("A union requires between one and 128 alternatives.", nameof(fields));
        }

        var children = Struct(fields).Field.Nested!.Children;
        var ids = new int[children.Length];
        for (var index = 0; index < ids.Length; index++)
        {
            ids[index] = index;
        }

        var result = Create(ArrowIpc.UnionType, mode, children);
        return new(result.Field with { Nested = new(ArrowIpc.UnionType, mode, children) { UnionTypeIds = ids } });
    }

    /// <summary>Creates a list descriptor after validating the element.</summary>
    /// <param name="element">The element descriptor.</param>
    /// <param name="kind">The Arrow list type tag.</param>
    /// <param name="size">The fixed list size.</param>
    /// <returns>The bounded list descriptor.</returns>
    private static ArrowNestedType CreateList(ArrowNestedType element, byte kind, int size)
    {
        ArgumentNullException.ThrowIfNull(element);
        return Create(kind, size, [element.Field with { Name = "item", Nullable = true }]);
    }

    /// <summary>Creates a nested field within the supported depth and node bounds.</summary>
    /// <param name="kind">The Arrow type tag.</param>
    /// <param name="size">The fixed list size.</param>
    /// <param name="children">Owned child descriptors.</param>
    /// <returns>The bounded nested descriptor.</returns>
    /// <exception cref="ArgumentException">The schema exceeds a supported bound.</exception>
    private static ArrowNestedType Create(byte kind, int size, ArrowIpcField[] children)
    {
        var nodes = 1;
        foreach (var child in children)
        {
            var childNodes = child.SchemaNodeCount;
            if (childNodes > ArrowIpc.MaximumFields - nodes)
            {
                throw new ArgumentException("The nested schema exceeds the field limit.", nameof(children));
            }

            nodes += childNodes;
        }

        var field = new ArrowIpcField(string.Empty, true, 0, false, false) { Nested = new(kind, size, children) };
        if (field.Nested.Depth > ArrowIpc.MaximumNesting)
        {
            throw new ArgumentException("The nested schema exceeds the supported depth or field limit.", nameof(children));
        }

        return new(field);
    }
}
