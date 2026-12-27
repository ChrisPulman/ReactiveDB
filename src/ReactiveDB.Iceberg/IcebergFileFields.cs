// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Finds the physical field names of a data file by their stable identifiers.</summary>
internal static class IcebergFileFields
{
    /// <summary>Reads the identifiers without decoding rows.</summary>
    /// <param name="format">File format from the manifest.</param>
    /// <param name="stream">Seekable data file. Its position moves to the start.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Physical names by identifier.</returns>
    /// <exception cref="FormatException">The file has no identifiers, or repeats one.</exception>
    internal static async ValueTask<Dictionary<int, string>> ReadAsync(IcebergFileFormat format, Stream stream, CancellationToken token)
    {
        var names = new Dictionary<int, string>();
        switch (format)
        {
            case IcebergFileFormat.Avro:
            {
                var index = await AvroFile.ReadIndexAsync(stream, token).ConfigureAwait(false);
                using var schema = JsonDocument.Parse(index.WriterSchema);
                CollectAvro(schema.RootElement, names);
                break;
            }

            case IcebergFileFormat.Orc:
            {
                CollectOrc(await OrcFile.ReadMetadataAsync(stream, token).ConfigureAwait(false), names);
                break;
            }

            default:
            {
                foreach (var row in await Parquet.ReadSchemaAsync(stream, token).ConfigureAwait(false))
                {
                    Add(names, row.FieldId, row.Name);
                }

                break;
            }
        }

        stream.Position = 0;
        return names.Count == 0 ? throw new FormatException("An Iceberg data file has no field identifiers. Name mapping is unsupported.") : names;
    }

    /// <summary>Visits every record field of an Avro schema.</summary>
    /// <param name="schema">Schema element.</param>
    /// <param name="names">Destination.</param>
    private static void CollectAvro(JsonElement schema, Dictionary<int, string> names)
    {
        if (schema.ValueKind == JsonValueKind.Array)
        {
            foreach (var branch in schema.EnumerateArray())
            {
                CollectAvro(branch, names);
            }

            return;
        }

        if (schema.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (schema.TryGetProperty("fields", out var fields))
        {
            foreach (var field in fields.EnumerateArray())
            {
                Add(names, IcebergTable.OptionalInteger(field, "field-id"), IcebergTable.RequiredText(field, "name"));
            }

            CollectAvro(fields, names);
            return;
        }

        foreach (var property in schema.EnumerateObject())
        {
            if (property.Name is "type" or "items" or "values")
            {
                CollectAvro(property.Value, names);
            }
        }
    }

    /// <summary>Reads the identifier attributes of an ORC schema.</summary>
    /// <param name="metadata">File metadata.</param>
    /// <param name="names">Destination.</param>
    /// <exception cref="FormatException">An identifier is not an integer.</exception>
    private static void CollectOrc(OrcMetadata metadata, Dictionary<int, string> names)
    {
        foreach (var type in metadata.Types)
        {
            for (var index = 0; index < type.FieldNames.Count; index++)
            {
                if (!metadata.Types[(int)type.Children[index]].Attributes.TryGetValue("iceberg.id", out var text))
                {
                    continue;
                }

                if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                {
                    throw new FormatException("An Iceberg ORC field identifier is not an integer.");
                }

                Add(names, id, type.FieldNames[index]);
            }
        }
    }

    /// <summary>Adds one optional identifier.</summary>
    /// <param name="names">Destination.</param>
    /// <param name="id">Identifier, or null for a structural node.</param>
    /// <param name="name">Physical name.</param>
    /// <exception cref="FormatException">The identifier repeats.</exception>
    private static void Add(Dictionary<int, string> names, long? id, string name)
    {
        if (id is { } value && !names.TryAdd(checked((int)value), name))
        {
            throw new FormatException("An Iceberg data file repeats a field identifier.");
        }
    }
}
