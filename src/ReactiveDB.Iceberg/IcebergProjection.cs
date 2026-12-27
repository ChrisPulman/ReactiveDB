// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Projects the rows of one data file to the selected table schema.</summary>
/// <param name="columns">Table columns.</param>
/// <param name="names">Physical names by field identifier.</param>
/// <param name="constants">Identity partition values by source field identifier.</param>
internal sealed class IcebergProjection(IcebergField[] columns, Dictionary<int, string> names, Dictionary<int, object?> constants)
{
    /// <summary>Lineage column with the row identifier.</summary>
    internal const string RowIdName = "_row_id";

    /// <summary>Lineage column with the sequence number of the last update.</summary>
    internal const string LastUpdatedName = "_last_updated_sequence_number";

    /// <summary>Reserved identifier of stored row identifiers.</summary>
    internal const int RowIdField = 2_147_483_540;

    /// <summary>Reserved identifier of stored update sequence numbers.</summary>
    internal const int LastUpdatedField = 2_147_483_539;

    /// <summary>Creates one logical row.</summary>
    /// <param name="row">Physical row.</param>
    /// <returns>Columns in schema order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Dictionary<string, object?> Read(IReadOnlyDictionary<string, object?> row) => ReadRecord(row, columns);

    /// <summary>Gets a stored lineage value.</summary>
    /// <param name="row">Physical row.</param>
    /// <param name="field">Reserved field identifier.</param>
    /// <param name="inherited">Value for rows without a stored value.</param>
    /// <returns>The stored or inherited value.</returns>
    /// <exception cref="FormatException">The stored value is not a nonnegative integer.</exception>
    internal object? ReadLineage(IReadOnlyDictionary<string, object?> row, int field, long? inherited)
    {
        if (!names.TryGetValue(field, out var name) || row.GetValueOrDefault(name) is not { } value)
        {
            return inherited;
        }

        return value is long and >= 0 ? value : throw new FormatException("A stored Iceberg row lineage value is not a nonnegative 64-bit integer.");
    }

    /// <summary>Gets the effective default of a field that is absent from the file.</summary>
    /// <param name="field">Schema field.</param>
    /// <returns>An isolated value, or null.</returns>
    /// <exception cref="FormatException">A required field has no default.</exception>
    private static object? ReadDefault(IcebergField field)
    {
        if (field.Default is null)
        {
            return field.IsRequired ? throw new FormatException($"An Iceberg data file does not contain the required field '{field.Name}', which has no initial-default.") : null;
        }

        if (field.Type.Kind != IcebergTypeKind.Record)
        {
            return Isolate(field.Default);
        }

        var result = new Dictionary<string, object?>(field.Type.Fields.Length, StringComparer.Ordinal);
        foreach (var child in field.Type.Fields)
        {
            result.Add(child.Name, ReadDefault(child));
        }

        return result;
    }

    /// <summary>Prevents callers from changing shared bytes.</summary>
    /// <param name="value">Shared value.</param>
    /// <returns>An isolated value.</returns>
    private static object? Isolate(object? value) => value is byte[] bytes ? bytes.Clone() : value;

    /// <summary>Reads the entries of the map representations of the three file formats.</summary>
    /// <param name="value">Physical map.</param>
    /// <returns>Physical keys and values, or null for another physical type.</returns>
    private static List<(object Key, object? Value)>? ReadEntries(object value)
    {
        var entries = new List<(object Key, object? Value)>();
        switch (value)
        {
            case IReadOnlyList<KeyValuePair<object, object?>> pairs:
            {
                foreach (var pair in pairs)
                {
                    entries.Add((pair.Key, pair.Value));
                }

                return entries;
            }

            case IDictionary dictionary:
            {
                foreach (DictionaryEntry pair in dictionary)
                {
                    entries.Add((pair.Key, pair.Value));
                }

                return entries;
            }

            case IReadOnlyList<object?> records:
            {
                foreach (var record in records)
                {
                    if (record is not IReadOnlyDictionary<string, object?> pair || pair.GetValueOrDefault("key") is not { } key)
                    {
                        return null;
                    }

                    entries.Add((key, pair.GetValueOrDefault("value")));
                }

                return entries;
            }

            default:
                return null;
        }
    }

    /// <summary>Creates a record from physical fields and defaults.</summary>
    /// <param name="row">Physical record.</param>
    /// <param name="fields">Schema fields.</param>
    /// <returns>The logical record.</returns>
    private Dictionary<string, object?> ReadRecord(IReadOnlyDictionary<string, object?> row, IcebergField[] fields)
    {
        var result = new Dictionary<string, object?>(fields.Length, StringComparer.Ordinal);
        foreach (var field in fields)
        {
            result.Add(field.Name, ReadField(row, field));
        }

        return result;
    }

    /// <summary>Resolves one field by its identifier.</summary>
    /// <param name="row">Physical record.</param>
    /// <param name="field">Schema field.</param>
    /// <returns>The logical value.</returns>
    /// <exception cref="FormatException">The file places the field in another record.</exception>
    private object? ReadField(IReadOnlyDictionary<string, object?> row, IcebergField field)
    {
        if (names.TryGetValue(field.Id, out var name))
        {
            return row.TryGetValue(name, out var value) ? ReadValue(value, field) : throw new FormatException($"An Iceberg data file stores the field '{field.Name}' in another record.");
        }

        return constants.TryGetValue(field.Id, out var constant) ? ReadValue(Isolate(constant), field) : ReadDefault(field);
    }

    /// <summary>Converts one physical value.</summary>
    /// <param name="value">Physical value.</param>
    /// <param name="field">Schema field.</param>
    /// <returns>The logical value.</returns>
    /// <exception cref="FormatException">A required value is null or the physical type is incompatible.</exception>
    private object? ReadValue(object? value, IcebergField field)
    {
        if (value is null)
        {
            return field.IsRequired ? throw new FormatException($"An Iceberg data file stores null in the required field '{field.Name}'.") : null;
        }

        switch (field.Type.Kind)
        {
            case IcebergTypeKind.Record when value is IReadOnlyDictionary<string, object?> record:
                return ReadRecord(record, field.Type.Fields);
            case IcebergTypeKind.List when value is IReadOnlyList<object?> list:
            {
                var elements = new object?[list.Count];
                for (var index = 0; index < elements.Length; index++)
                {
                    elements[index] = ReadValue(list[index], field.Type.Fields[0]);
                }

                return ImmutableCollectionsMarshal.AsImmutableArray(elements);
            }

            case IcebergTypeKind.Map when ReadEntries(value) is { } entries:
            {
                var pairs = new KeyValuePair<object, object?>[entries.Count];
                for (var index = 0; index < pairs.Length; index++)
                {
                    pairs[index] = new(ReadValue(entries[index].Key, field.Type.Fields[0])!, ReadValue(entries[index].Value, field.Type.Fields[1]));
                }

                return pairs;
            }

            default:
                return IcebergValue.Read(value, field);
        }
    }
}
