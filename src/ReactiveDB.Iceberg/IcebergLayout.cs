// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Version 3 schema and lineage information of one selected snapshot.</summary>
/// <param name="Columns">Table columns in schema order.</param>
/// <param name="Partitions">Names of identity partition fields by specification and source field identifier.</param>
/// <param name="FirstRowId">First row identifier of the snapshot, or null for a snapshot from an older format version.</param>
internal sealed record IcebergLayout(IcebergField[] Columns, Dictionary<long, Dictionary<int, string>> Partitions, long? FirstRowId)
{
    /// <summary>Reads the version 3 information.</summary>
    /// <param name="root">Metadata root.</param>
    /// <param name="snapshot">Selected snapshot.</param>
    /// <param name="useCurrentSchema">Whether the current table schema replaces the snapshot schema.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="FormatException">Required metadata is absent or inconsistent.</exception>
    /// <exception cref="NotSupportedException">The table is encrypted.</exception>
    internal static IcebergLayout Parse(JsonElement root, JsonElement snapshot, bool useCurrentSchema)
    {
        if (root.TryGetProperty("encryption-keys", out var keys) && keys.ValueKind == JsonValueKind.Array && keys.GetArrayLength() != 0)
        {
            throw new NotSupportedException("Iceberg tables with encryption-keys are unsupported.");
        }

        if (snapshot.TryGetProperty("key-id", out var key) && key.ValueKind != JsonValueKind.Null)
        {
            throw new NotSupportedException("Iceberg snapshots with an encryption key-id are unsupported.");
        }

        if (IcebergTable.RequiredInteger(root, "next-row-id") < 0)
        {
            throw new FormatException("The Iceberg next-row-id must not be negative.");
        }

        var firstRowId = IcebergTable.OptionalInteger(snapshot, "first-row-id");
        if (firstRowId < 0)
        {
            throw new FormatException("The Iceberg first-row-id must not be negative.");
        }

        var schemaId = useCurrentSchema ? null : IcebergTable.OptionalInteger(snapshot, "schema-id");
        return new(ReadSchema(root, schemaId ?? IcebergTable.RequiredInteger(root, "current-schema-id")), ReadPartitions(root), firstRowId);
    }

    /// <summary>Reads one table schema.</summary>
    /// <param name="root">Metadata root.</param>
    /// <param name="identifier">Schema identifier.</param>
    /// <returns>Table columns.</returns>
    /// <exception cref="FormatException">The schema is absent or repeated.</exception>
    private static IcebergField[] ReadSchema(JsonElement root, long identifier)
    {
        IcebergField[]? result = null;
        foreach (var schema in ReadArray(root, "schemas"))
        {
            if (IcebergTable.RequiredInteger(schema, "schema-id") != identifier)
            {
                continue;
            }

            result = result is null ? IcebergType.ParseFields(schema, []) : throw new FormatException("The Iceberg metadata repeats a schema identifier.");
        }

        return result ?? throw new FormatException($"The Iceberg metadata does not contain schema {identifier}.");
    }

    /// <summary>Reads the partition fields that store unchanged column values.</summary>
    /// <param name="root">Metadata root.</param>
    /// <returns>Partition names by specification and source identifier.</returns>
    /// <exception cref="FormatException">A specification repeats.</exception>
    private static Dictionary<long, Dictionary<int, string>> ReadPartitions(JsonElement root)
    {
        var result = new Dictionary<long, Dictionary<int, string>>();
        foreach (var specification in ReadArray(root, "partition-specs"))
        {
            var identities = new Dictionary<int, string>();
            foreach (var field in ReadArray(specification, "fields"))
            {
                if (IcebergTable.RequiredText(field, "transform") != "identity")
                {
                    continue;
                }

                identities[checked((int)IcebergTable.RequiredInteger(field, "source-id"))] = IcebergTable.RequiredText(field, "name");
            }

            if (!result.TryAdd(IcebergTable.RequiredInteger(specification, "spec-id"), identities))
            {
                throw new FormatException("The Iceberg metadata repeats a partition specification.");
            }
        }

        return result;
    }

    /// <summary>Reads a required array.</summary>
    /// <param name="value">Metadata object.</param>
    /// <param name="name">Property name.</param>
    /// <returns>The array elements.</returns>
    /// <exception cref="FormatException">The property is absent or invalid.</exception>
    private static JsonElement.ArrayEnumerator ReadArray(JsonElement value, string name) =>
        value.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array ? array.EnumerateArray() : throw new FormatException($"The Iceberg metadata requires the array '{name}'.");
}
