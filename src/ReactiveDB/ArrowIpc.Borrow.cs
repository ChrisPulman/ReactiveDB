// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Explicit caller-owned managed column exchange.</summary>
public static partial class ArrowIpc
{
    /// <summary>Creates a batch retaining caller-owned column arrays without retaining copies of their values.</summary>
    /// <param name="schema">Ordered column names and logical types, snapshotted at the call.</param>
    /// <param name="columns">One array per schema field, each containing exactly <paramref name="length"/> values.</param>
    /// <param name="length">Logical row count, including for an empty schema.</param>
    /// <returns>A borrowed managed batch.</returns>
    /// <exception cref="ArgumentException">Schema, column dimensions, or a value is invalid.</exception>
    /// <exception cref="ArgumentNullException">A required input, field type, or column is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The length exceeds supported batch dimensions.</exception>
    /// <remarks>
    /// Keep every array and mutable descendant unchanged while this batch, any slice, or any asynchronous
    /// operation using them remains in use. The caller retains ownership; the library never disposes input
    /// storage. Use <see cref="ArrowManagedBatch.ToOwned"/> to detach before reusing input storage.
    /// Validation may allocate temporary snapshots. IPC output still encodes values into new byte buffers.
    /// </remarks>
    public static ArrowManagedBatch BorrowBatch(
        IReadOnlyDictionary<string, ArrowNestedType> schema,
        IReadOnlyList<object?[]> columns,
        int length)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, MaximumBatchRows);
        if (schema.Count != columns.Count)
        {
            throw new ArgumentException("Each Arrow field requires one column.", nameof(columns));
        }

        var fields = new List<ArrowIpcField>();
        var storage = new List<object?[]>();
        var nodes = 0;
        foreach (var (name, type) in schema)
        {
            ArgumentException.ThrowIfNullOrEmpty(name, nameof(schema));
            ArgumentNullException.ThrowIfNull(type);
            var field = type.Field with { Name = name };
            if (field.SchemaNodeCount > MaximumFields - nodes)
            {
                throw new ArgumentException("Schema contains too many fields.", nameof(schema));
            }

            nodes += field.SchemaNodeCount;
            var values = columns[fields.Count];
            ArgumentNullException.ThrowIfNull(values);
            if (values.Length != length)
            {
                throw new ArgumentException("Arrow column length does not match the batch.", nameof(columns));
            }

            var valueType = ExportType(field);
            foreach (var value in values)
            {
                _ = SnapshotValue(value, valueType, field);
            }

            fields.Add(field);
            storage.Add(values);
        }

        return new([.. fields], [.. storage], 0, length, true);
    }

    /// <summary>Validates and copies the declared fields of a borrowed logical value.</summary>
    /// <param name="value">Caller-owned value.</param>
    /// <param name="field">Declared schema field.</param>
    /// <returns>A schema-shaped independent value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object? SnapshotBorrowedValue(object? value, in ArrowIpcField field) => SnapshotValue(value, ExportType(field), field);
}
