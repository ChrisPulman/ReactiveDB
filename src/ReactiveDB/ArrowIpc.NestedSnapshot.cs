// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
        if (value is byte[] binary)
        {
            return binary.AsSpan().ToArray();
        }

        if (value is object?[] items)
        {
            var copy = new object?[items.Length];
            for (var index = 0; index < items.Length; index++)
            {
                copy[index] = CopyNested(items[index]);
            }

            return copy;
        }

        if (value is Dictionary<string, object?> fields)
        {
            var copy = new Dictionary<string, object?>(fields.Count, fields.Comparer);
            foreach (var (name, fieldValue) in fields)
            {
                copy.Add(name, CopyNested(fieldValue));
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

        return nested.Kind == StructType ? SnapshotStruct(value, nested) : SnapshotList(value, nested);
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
}
