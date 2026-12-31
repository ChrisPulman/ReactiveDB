// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Snapshots nested Arrow values.</summary>
public static partial class ArrowIpc
{
    /// <summary>Message used when a nested value does not match its schema.</summary>
    private const string NestedSchemaMismatch = "Value does not match schema.";

    /// <summary>Copies the mutable values in a decoded nested value.</summary>
    /// <param name="value">The value to copy.</param>
    /// <returns>A recursively independent copy of the value.</returns>
    internal static object? CopyNested(object? value)
    {
        var remaining = long.MaxValue;
        return CopyNested(value, ref remaining);
    }

    /// <summary>Copies mutable payloads while limiting expansion from repeated list-view ranges.</summary>
    /// <param name="value">Decoded value.</param>
    /// <param name="remaining">Remaining payload bytes, including container slots.</param>
    /// <returns>An independent value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static object? CopyNested(object? value, ref long remaining) => CopyNested(value, ref remaining, null);

    /// <summary>Copies mutable payloads and resolves dictionary children against the current batch's dictionaries.</summary>
    /// <param name="value">Decoded value or deferred dictionary index.</param>
    /// <param name="remaining">Remaining copy allowance.</param>
    /// <param name="dictionaries">Current dictionary state, or null to retain deferred indices.</param>
    /// <returns>An owned value with current dictionary values when available.</returns>
    private static object? CopyNested(object? value, ref long remaining, Dictionary<long, List<object?>>? dictionaries)
    {
        if (dictionaries is not null)
        {
            if (value is DictionaryIndex index)
            {
                return ResolveDictionaryIndex(index, dictionaries, ref remaining);
            }

            if (value is DictionaryMapEntries map)
            {
                return ResolveDictionaryMap(map, dictionaries, ref remaining);
            }
        }

        return CopyNestedPayload(value, ref remaining, dictionaries);
    }

    /// <summary>Copies nested container payloads using the current dictionary resolution context.</summary>
    /// <param name="value">Decoded container or scalar.</param>
    /// <param name="remaining">Remaining copy allowance.</param>
    /// <param name="dictionaries">Current dictionaries, or null to retain references.</param>
    /// <returns>An owned payload.</returns>
    /// <exception cref="FormatException">A resolved map key is null.</exception>
    private static object? CopyNestedPayload(object? value, ref long remaining, Dictionary<long, List<object?>>? dictionaries)
    {
        if (value is byte[] binary)
        {
            ChargeCopy(binary.Length, ref remaining);
            return binary.AsSpan().ToArray();
        }

        if (value is ArrowUnionValue union)
        {
            return union with { Value = CopyNested(union.Value, ref remaining, dictionaries) };
        }

        if (value is KeyValuePair<object, object?>[] entries)
        {
            ChargeCopy((long)entries.Length * PairWords * IntPtr.Size, ref remaining);
            var copy = new KeyValuePair<object, object?>[entries.Length];
            for (var index = 0; index < entries.Length; index++)
            {
                var key = CopyNested(entries[index].Key, ref remaining, dictionaries) ?? throw new FormatException("Arrow map keys cannot be null.");
                copy[index] = new(key, CopyNested(entries[index].Value, ref remaining, dictionaries));
            }

            return copy;
        }

        if (value is object?[] items)
        {
            ChargeCopy((long)items.Length * IntPtr.Size, ref remaining);
            var copy = new object?[items.Length];
            for (var index = 0; index < items.Length; index++)
            {
                copy[index] = CopyNested(items[index], ref remaining, dictionaries);
            }

            return copy;
        }

        if (value is IReadOnlyDictionary<string, object?> fields)
        {
            ChargeCopy((long)fields.Count * PairWords * IntPtr.Size, ref remaining);
            var comparer = fields is Dictionary<string, object?> dictionary ? dictionary.Comparer : StringComparer.Ordinal;
            var copy = new Dictionary<string, object?>(fields.Count, comparer);
            foreach (var (name, fieldValue) in fields)
            {
                copy.Add(name, CopyNested(fieldValue, ref remaining, dictionaries));
            }

            return copy;
        }

        return value;
    }

    /// <summary>Validates and snapshots a value using its logical field descriptor.</summary>
    /// <param name="value">The source value.</param>
    /// <param name="type">The expected CLR type.</param>
    /// <param name="field">The logical field descriptor.</param>
    /// <returns>A snapshot of the value.</returns>
    /// <exception cref="ArgumentException">The value does not match the schema.</exception>
    private static object? SnapshotValue(object? value, Type type, in ArrowIpcField field)
    {
        if (value is null)
        {
            return null;
        }

        if (field.Nested is not { } nested)
        {
            if (value == DBNull.Value || value.GetType() != type)
            {
                throw new ArgumentException(NestedSchemaMismatch, nameof(value));
            }

            return value is byte[] binary ? binary.AsSpan().ToArray() : value;
        }

        return nested.Kind switch
        {
            RunEndType => SnapshotValue(value, type, nested.Children[RunValueColumn]),
            UnionType => SnapshotUnion(value, nested),
            StructType => SnapshotStruct(value, nested),
            MapType => SnapshotMap(value, nested),
            _ => SnapshotList(value, nested),
        };
    }

    /// <summary>Validates and snapshots the ordered entries of a map value.</summary>
    /// <param name="value">The source value.</param>
    /// <param name="nested">The map layout.</param>
    /// <returns>A snapshot of the map entries.</returns>
    /// <exception cref="ArgumentException">The value does not match the schema or contains a null key.</exception>
    private static KeyValuePair<object, object?>[] SnapshotMap(object value, ArrowChildLayout nested)
    {
        if (value is not KeyValuePair<object, object?>[] entries)
        {
            throw new ArgumentException(NestedSchemaMismatch, nameof(value));
        }

        var entry = nested.Children[0].Nested!;
        var key = entry.Children[0];
        var item = entry.Children[1];
        var keyType = ExportType(key);
        var itemType = ExportType(item);
        var copy = new KeyValuePair<object, object?>[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            if (entries[index].Key is null)
            {
                throw new ArgumentException(NestedSchemaMismatch, nameof(value));
            }

            copy[index] = new(
                SnapshotValue(entries[index].Key, keyType, key)!,
                SnapshotValue(entries[index].Value, itemType, item));
        }

        return copy;
    }

    /// <summary>Validates and snapshots the children of a struct value.</summary>
    /// <param name="value">The source value.</param>
    /// <param name="nested">The struct layout.</param>
    /// <returns>A snapshot of the struct.</returns>
    /// <exception cref="ArgumentException">The value does not match the schema.</exception>
    private static Dictionary<string, object?> SnapshotStruct(object value, ArrowChildLayout nested)
    {
        if (value is not IReadOnlyDictionary<string, object?> fields)
        {
            throw new ArgumentException(NestedSchemaMismatch, nameof(value));
        }

        var copy = new Dictionary<string, object?>(nested.Children.Length);
        foreach (var child in nested.Children)
        {
            _ = fields.TryGetValue(child.Name, out var fieldValue);
            copy.Add(child.Name, SnapshotValue(fieldValue, ExportType(child), child));
        }

        return copy;
    }

    /// <summary>Validates and snapshots the elements of a list value.</summary>
    /// <param name="value">The source value.</param>
    /// <param name="nested">The list layout.</param>
    /// <returns>A snapshot of the list.</returns>
    /// <exception cref="ArgumentException">The value does not match the schema.</exception>
    private static object?[] SnapshotList(object value, ArrowChildLayout nested)
    {
        if (value.GetType() != typeof(object[]) || (nested.Kind == FixedSizeListType && ((object?[])value).Length != nested.Size))
        {
            throw new ArgumentException(NestedSchemaMismatch, nameof(value));
        }

        var items = (object?[])value;
        var element = nested.Children[0];
        var elementType = ExportType(element);
        var result = new object?[items.Length];
        for (var index = 0; index < items.Length; index++)
        {
            result[index] = SnapshotValue(items[index], elementType, element);
        }

        return result;
    }

    /// <summary>Reserves bytes before allocating an overlapping view's copy.</summary>
    /// <param name="bytes">Required payload.</param>
    /// <param name="remaining">Available bytes.</param>
    /// <exception cref="InvalidDataException">Overlapping ranges expand beyond the payload limit.</exception>
    private static void ChargeCopy(long bytes, ref long remaining)
    {
        if (bytes > remaining)
        {
            throw new InvalidDataException("Arrow list-view expansion exceeds the decoded payload limit.");
        }

        remaining -= bytes;
    }
}
