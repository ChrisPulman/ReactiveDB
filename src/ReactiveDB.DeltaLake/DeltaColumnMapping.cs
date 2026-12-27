// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Projects physical Parquet columns to the logical table schema.</summary>
internal sealed class DeltaColumnMapping
{
    /// <summary>Data columns in schema order.</summary>
    private readonly DeltaColumn[] _columns;

    /// <summary>Whether columns are found by Parquet field identifier.</summary>
    private readonly bool _byId;

    /// <summary>Physical partition names by logical name.</summary>
    private readonly Dictionary<string, string> _partitions = [];

    /// <summary>Initializes a new instance of the <see cref="DeltaColumnMapping"/> class.</summary>
    /// <param name="fields">Schema fields.</param>
    /// <param name="partitions">Logical partition names.</param>
    /// <param name="byId">Whether columns are found by Parquet field identifier.</param>
    internal DeltaColumnMapping(JsonElement fields, Dictionary<string, string> partitions, bool byId)
    {
        _byId = byId;
        var columns = new List<DeltaColumn>();
        foreach (var column in ParseFields(fields, []))
        {
            if (partitions.ContainsKey(column.Name))
            {
                _partitions.Add(column.Name, column.Physical!);
            }
            else
            {
                columns.Add(column);
            }
        }

        _columns = [.. columns];
    }

    /// <summary>Builds one logical record. Columns that the file does not have are null.</summary>
    /// <param name="row">Physical record.</param>
    /// <param name="columns">Bound columns.</param>
    /// <returns>The logical record in schema order.</returns>
    internal static Dictionary<string, object?> Project(IReadOnlyDictionary<string, object?> row, DeltaColumn[] columns)
    {
        var result = new Dictionary<string, object?>(columns.Length, StringComparer.Ordinal);
        foreach (var column in columns)
        {
            result.Add(column.Name, column.Physical is { } name ? Project(Find(row, name), column.Type) : null);
        }

        return result;
    }

    /// <summary>Binds the schema of a table without column mapping, whose files use the logical names.</summary>
    /// <param name="fields">Schema fields.</param>
    /// <param name="partitions">Logical partition names.</param>
    /// <returns>Data columns in schema order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static DeltaColumn[] Unmapped(JsonElement fields, Dictionary<string, string> partitions) =>
        Array.FindAll(ParseFields(fields, null), column => !partitions.ContainsKey(column.Name));

    /// <summary>Gets the name used by partition values in the log.</summary>
    /// <param name="name">Logical partition name.</param>
    /// <returns>The physical name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string PartitionName(string name) => _partitions[name];

    /// <summary>Matches the mapping with one data file.</summary>
    /// <param name="stream">Seekable Parquet file.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The columns with their names in this file.</returns>
    /// <exception cref="FormatException">Id mode requires unique field identifiers in the file.</exception>
    internal async ValueTask<DeltaColumn[]> BindAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (!_byId)
        {
            return _columns;
        }

        var names = new Dictionary<long, string>();
        foreach (var row in await Parquet.ReadSchemaAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            if (row.FieldId is { } id && !names.TryAdd(id, row.Name))
            {
                throw new FormatException("A Delta data file repeats a Parquet field identifier.");
            }
        }

        return names.Count == 0
            ? throw new FormatException("Delta column mapping by id requires Parquet field identifiers in every data file.")
            : Bind(_columns, names);
    }

    /// <summary>Finds a physical value. Column names are unique regardless of case.</summary>
    /// <param name="row">Physical record.</param>
    /// <param name="name">Physical name.</param>
    /// <returns>The value, or null when the file does not have the column.</returns>
    private static object? Find(IReadOnlyDictionary<string, object?> row, string name)
    {
        if (row.TryGetValue(name, out var value))
        {
            return value;
        }

        foreach (var pair in row)
        {
            if (pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }

        return null;
    }

    /// <summary>Renames fields inside a nested value.</summary>
    /// <param name="value">Physical value.</param>
    /// <param name="type">Nested mapping, or null when nothing can be renamed.</param>
    /// <returns>The logical value.</returns>
    /// <exception cref="FormatException">The physical value has another shape.</exception>
    private static object? Project(object? value, DeltaColumnType? type)
    {
        if (value is null || type is null)
        {
            return value;
        }

        if (type.Fields is { } fields && value is IReadOnlyDictionary<string, object?> record)
        {
            return Project(record, fields);
        }

        if (type.IsMap && value is IReadOnlyList<KeyValuePair<object, object?>> map)
        {
            var entries = new KeyValuePair<object, object?>[map.Count];
            for (var index = 0; index < entries.Length; index++)
            {
                entries[index] = new(Project(map[index].Key, type.Key)!, Project(map[index].Value, type.Value));
            }

            return entries;
        }

        return type is { Fields: null, IsMap: false } && value is IReadOnlyList<object?> list
            ? ProjectList(list, type.Value)
            : throw new FormatException("A Delta data file column does not have the nested type of the table schema.");
    }

    /// <summary>Renames fields inside list elements.</summary>
    /// <param name="list">Physical elements.</param>
    /// <param name="type">Element mapping.</param>
    /// <returns>Logical elements.</returns>
    private static ImmutableArray<object?> ProjectList(IReadOnlyList<object?> list, DeltaColumnType? type)
    {
        var elements = new object?[list.Count];
        for (var index = 0; index < elements.Length; index++)
        {
            elements[index] = Project(list[index], type);
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(elements);
    }

    /// <summary>Replaces mapped names with the names of one file.</summary>
    /// <param name="columns">Mapped columns.</param>
    /// <param name="names">File names by field identifier.</param>
    /// <returns>Bound columns.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DeltaColumn[] Bind(DeltaColumn[] columns, Dictionary<long, string> names) =>
        Array.ConvertAll(columns, column => column with { Physical = names.GetValueOrDefault(column.Id), Type = Bind(column.Type, names) });

    /// <summary>Binds nested fields.</summary>
    /// <param name="type">Nested mapping.</param>
    /// <param name="names">File names by field identifier.</param>
    /// <returns>Bound nested mapping.</returns>
    private static DeltaColumnType? Bind(DeltaColumnType? type, Dictionary<long, string> names) =>
        type is null ? null : new(type.Fields is null ? null : Bind(type.Fields, names), type.IsMap, Bind(type.Key, names), Bind(type.Value, names));

    /// <summary>Reads the fields of one struct.</summary>
    /// <param name="fields">Schema fields.</param>
    /// <param name="ids">Identifiers used by the table, or null when it has no column mapping.</param>
    /// <returns>Mapped columns.</returns>
    /// <exception cref="FormatException">A name or identifier is missing or repeated.</exception>
    private static DeltaColumn[] ParseFields(JsonElement fields, HashSet<long>? ids)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var physicalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<DeltaColumn>();
        foreach (var field in fields.EnumerateArray())
        {
            var name = DeltaPartitionSchema.ReadString(DeltaPartitionSchema.ReadProperty(field, "name"));
            var (physical, id) = ids is null ? (name, 0) : ParseIdentity(field, ids);
            DeltaPartitionSchema.AddUnique(names, name);
            DeltaPartitionSchema.AddUnique(physicalNames, physical);
            result.Add(new(name, physical, id, ParseType(DeltaPartitionSchema.ReadProperty(field, "type"), ids)));
        }

        return [.. result];
    }

    /// <summary>Reads the column mapping of one field.</summary>
    /// <param name="field">Schema field.</param>
    /// <param name="ids">Identifiers used by the table.</param>
    /// <returns>Physical name and identifier.</returns>
    /// <exception cref="FormatException">The name or identifier is missing or repeated.</exception>
    private static (string Physical, long Id) ParseIdentity(JsonElement field, HashSet<long> ids)
    {
        var metadata = DeltaPartitionSchema.ReadProperty(field, "metadata");
        var physical = DeltaPartitionSchema.ReadString(DeltaPartitionSchema.ReadProperty(metadata, "delta.columnMapping.physicalName"));
        var identifier = DeltaPartitionSchema.ReadProperty(metadata, "delta.columnMapping.id");
        return identifier.ValueKind == JsonValueKind.Number && identifier.TryGetInt64(out var id) && ids.Add(id)
            ? (physical, id)
            : throw new FormatException("Delta column mapping identifiers must be unique integers.");
    }

    /// <summary>Finds named fields inside a type.</summary>
    /// <param name="schema">Schema type.</param>
    /// <param name="ids">Identifiers used by the table, or null when it has no column mapping.</param>
    /// <returns>Nested mapping, or null when the type has no named fields.</returns>
    /// <exception cref="NotSupportedException">The nested type is unknown.</exception>
    private static DeltaColumnType? ParseType(JsonElement schema, HashSet<long>? ids)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            _ = DeltaPartitionSchema.ReadString(schema);
            return null;
        }

        var name = DeltaPartitionSchema.ReadString(DeltaPartitionSchema.ReadProperty(schema, "type"));
        switch (name)
        {
            case "struct":
                return new(ParseFields(DeltaPartitionSchema.GetFields(schema), ids), false, null, null);
            case "array":
            {
                var element = ParseType(DeltaPartitionSchema.ReadProperty(schema, "elementType"), ids);
                return element is null ? null : new(null, false, null, element);
            }

            case "map":
            {
                var key = ParseType(DeltaPartitionSchema.ReadProperty(schema, "keyType"), ids);
                var value = ParseType(DeltaPartitionSchema.ReadProperty(schema, "valueType"), ids);
                return key is null && value is null ? null : new(null, true, key, value);
            }

            default:
                throw new NotSupportedException($"The Delta schema type '{name}' is unsupported.");
        }
    }
}
