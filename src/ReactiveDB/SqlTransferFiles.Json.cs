// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Streams composite values directly into the COPY writer.</summary>
internal static partial class SqlTransferFiles
{
    /// <summary>Writes one scalar or nested value in declaration order.</summary>
    /// <param name="writer">Current JSON output.</param>
    /// <param name="value">SQL value.</param>
    /// <param name="column">Top-level field for diagnostics.</param>
    /// <param name="token">Statement cancellation.</param>
    private static void WriteJsonCell(Utf8JsonWriter writer, object? value, string column, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        switch (value)
        {
            case SqlMap map:
            {
                WriteJsonMap(writer, map, column, token);
                break;
            }

            case SqlUnion.Value union:
            {
                writer.WriteStartObject();
                writer.WritePropertyName(union.Label);
                WriteJsonCell(writer, union.Member, column, token);
                writer.WriteEndObject();
                break;
            }

            case IReadOnlyDictionary<string, object?> fields:
            {
                writer.WriteStartObject();
                foreach (var field in fields)
                {
                    writer.WritePropertyName(field.Key);
                    WriteJsonCell(writer, field.Value, column, token);
                }

                writer.WriteEndObject();
                break;
            }

            case IReadOnlyList<object?> items:
            {
                writer.WriteStartArray();
                for (var index = 0; index < items.Count; index++)
                {
                    WriteJsonCell(writer, items[index], column, token);
                }

                writer.WriteEndArray();
                break;
            }

            default:
            {
                WriteJsonValue(writer, value, column);
                break;
            }
        }
    }

    /// <summary>Writes a SQL map whose keys have no property name as an array of entries.</summary>
    /// <param name="writer">Current JSON output.</param>
    /// <param name="map">Ordered key and value pairs.</param>
    /// <param name="column">Top-level field for diagnostics.</param>
    /// <param name="token">Statement cancellation.</param>
    private static void WriteJsonEntries(Utf8JsonWriter writer, SqlMap map, string column, CancellationToken token)
    {
        writer.WriteStartArray();
        for (var index = 0; index < map.Count; index++)
        {
            writer.WriteStartObject();
            writer.WritePropertyName(SqlCopyJsonMap.KeyProperty);
            WriteJsonCell(writer, map[index].Key, column, token);
            writer.WritePropertyName(SqlCopyJsonMap.ValueProperty);
            WriteJsonCell(writer, map[index].Value, column, token);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes ordered JSON properties for a SQL map.</summary>
    /// <param name="writer">Current JSON output.</param>
    /// <param name="map">Ordered key and value pairs.</param>
    /// <param name="column">Top-level field for diagnostics.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="NotSupportedException">A key cannot be represented uniquely.</exception>
    private static void WriteJsonMap(Utf8JsonWriter writer, SqlMap map, string column, CancellationToken token)
    {
        if (map.Count != 0 && SqlCopyJsonMap.IsComposite(map[0].Key))
        {
            WriteJsonEntries(writer, map, column, token);
            return;
        }

        writer.WriteStartObject();
        var names = map.Count > 1 ? new HashSet<string>(map.Count, StringComparer.Ordinal) : null;
        for (var index = 0; index < map.Count; index++)
        {
            var entry = map[index];
            var key = entry.Key switch
            {
                bool flag => flag ? "true" : "false",
                _ => Canonical(entry.Key, column),
            };

            if (names is not null && !names.Add(key))
            {
                throw new NotSupportedException($"COPY map keys in '{column}' produce duplicate JSON names.");
            }

            writer.WritePropertyName(key);
            WriteJsonCell(writer, entry.Value, column, token);
        }

        writer.WriteEndObject();
    }
}
