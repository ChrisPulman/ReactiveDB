// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Frozen;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Converts checkpoint records to the actions of the JSON log, so both follow the same rules.</summary>
internal static class DeltaCheckpointRow
{
    /// <summary>Fields used from each checkpoint action. Statistics and typed copies are not needed.</summary>
    private static readonly FrozenDictionary<string, string[]> Fields = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["protocol"] = ["minReaderVersion", "minWriterVersion", "readerFeatures", "writerFeatures"],
        ["metaData"] = ["format", "schemaString", "partitionColumns", "configuration"],
        ["add"] = ["path", "partitionValues", "deletionVector"],
        ["checkpointMetadata"] = ["version"],
        ["sidecar"] = ["path", "sizeInBytes"],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Converts one record.</summary>
    /// <param name="row">Checkpoint record with one column for each action.</param>
    /// <returns>The owned action document.</returns>
    /// <exception cref="FormatException">An action has an unexpected type.</exception>
    internal static JsonDocument Convert(IReadOnlyDictionary<string, object?> row)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var action in row)
            {
                if (action.Value is null)
                {
                    continue;
                }

                writer.WritePropertyName(action.Key);
                WriteAction(writer, action.Value, Fields.GetValueOrDefault(action.Key, []));
            }

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(buffer.WrittenMemory);
    }

    /// <summary>Writes the required fields of one action.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Action record.</param>
    /// <param name="fields">Required fields.</param>
    /// <exception cref="FormatException">The action is not a record.</exception>
    private static void WriteAction(Utf8JsonWriter writer, object value, string[] fields)
    {
        if (value is not IReadOnlyDictionary<string, object?> action)
        {
            throw new FormatException("A Delta checkpoint action must be a record.");
        }

        writer.WriteStartObject();
        foreach (var field in fields)
        {
            if (action.GetValueOrDefault(field) is not { } content)
            {
                continue;
            }

            writer.WritePropertyName(field);
            WriteValue(writer, content);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes one value. Absent record fields are omitted and null map values are kept.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Decoded Parquet value.</param>
    /// <exception cref="FormatException">The value has an unexpected type.</exception>
    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
            {
                writer.WriteNullValue();
                break;
            }

            case string text:
            {
                writer.WriteStringValue(text);
                break;
            }

            case int or long:
            {
                writer.WriteNumberValue(System.Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture));
                break;
            }

            case IReadOnlyDictionary<string, object?> record:
            {
                WriteAction(writer, record, [.. record.Keys]);
                break;
            }

            case IReadOnlyList<KeyValuePair<object, object?>> map:
            {
                WriteMap(writer, map);
                break;
            }

            case IReadOnlyList<object?> list:
            {
                writer.WriteStartArray();
                foreach (var item in list)
                {
                    WriteValue(writer, item);
                }

                writer.WriteEndArray();
                break;
            }

            default:
                throw new FormatException("A Delta checkpoint contains an unexpected value type.");
        }
    }

    /// <summary>Writes a map with text keys.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="map">Decoded entries.</param>
    /// <exception cref="FormatException">A key is not text.</exception>
    private static void WriteMap(Utf8JsonWriter writer, IReadOnlyList<KeyValuePair<object, object?>> map)
    {
        writer.WriteStartObject();
        foreach (var entry in map)
        {
            writer.WritePropertyName(entry.Key as string ?? throw new FormatException("A Delta checkpoint map requires text keys."));
            WriteValue(writer, entry.Value);
        }

        writer.WriteEndObject();
    }
}
