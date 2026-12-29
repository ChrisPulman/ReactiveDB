// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ReactiveDB.Sync;

/// <summary>Explicit AOT-safe persistence and wire codecs.</summary>
internal sealed class SyncJson
{
    /// <summary>Initializes a new instance of the <see cref="SyncJson"/> class.</summary>
    private SyncJson()
    {
        var options = new JsonSerializerOptions { TypeInfoResolver = JsonTypeInfoResolver.Combine() };
        SyncChange = JsonMetadataServices.CreateValueInfo<SyncChange>(options, new ChangeConverter());
        SyncChangeArray = JsonMetadataServices.CreateValueInfo<SyncChange[]>(options, new ChangeArrayConverter());
        SyncReplicaArray = JsonMetadataServices.CreateValueInfo<SyncReplica[]>(options, new ReplicaArrayConverter());
    }

    /// <summary>Gets the shared codecs.</summary>
    public static SyncJson Default { get; } = new();

    /// <summary>Gets the change codec.</summary>
    public JsonTypeInfo<SyncChange> SyncChange { get; }

    /// <summary>Gets the change array codec.</summary>
    public JsonTypeInfo<SyncChange[]> SyncChangeArray { get; }

    /// <summary>Gets the identity array codec.</summary>
    public JsonTypeInfo<SyncReplica[]> SyncReplicaArray { get; }

    /// <summary>Reads and writes the existing change object format.</summary>
    private sealed class ChangeConverter : JsonConverter<SyncChange>
    {
        /// <inheritdoc/>
        public override SyncChange Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            try
            {
                return ReadCore(ref reader);
            }
            catch (InvalidOperationException exception)
            {
                throw new JsonException("Invalid sync change value.", exception);
            }
            catch (FormatException exception)
            {
                throw new JsonException("Invalid sync change format.", exception);
            }
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, SyncChange value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteString("Replica", value.Replica);
            writer.WriteNumber("Sequence", value.Sequence);
            writer.WriteNumber("Clock", value.Clock);
            writer.WritePropertyName("Key");
            WriteText(writer, value.Key);
            writer.WritePropertyName("Value");
            WriteText(writer, value.Value);
            writer.WriteBoolean("Deleted", value.Deleted);
            writer.WriteString("Id", value.Id);
            writer.WriteEndObject();
        }

        /// <summary>Bounds the writer's scratch space even for a single large field.</summary>
        /// <param name="writer">Destination.</param>
        /// <param name="text">Field value.</param>
        private static void WriteText(Utf8JsonWriter writer, string? text)
        {
            const int segment = 4096;
            if (text is null)
            {
                writer.WriteNullValue();
                return;
            }

            var remaining = text.AsSpan();
            while (remaining.Length > segment)
            {
                writer.WriteStringValueSegment(remaining[..segment], false);
                remaining = remaining[segment..];
            }

            writer.WriteStringValueSegment(remaining, true);
        }

        /// <summary>Matches property tokens without allocating their names.</summary>
        /// <param name="reader">The current property token.</param>
        /// <returns>The recognized property.</returns>
        private static SyncJsonProperty Property(ref Utf8JsonReader reader)
        {
            if (reader.ValueTextEquals("Replica"u8))
            {
                return SyncJsonProperty.Replica;
            }

            if (reader.ValueTextEquals("Sequence"u8))
            {
                return SyncJsonProperty.Sequence;
            }

            if (reader.ValueTextEquals("Clock"u8))
            {
                return SyncJsonProperty.Clock;
            }

            if (reader.ValueTextEquals("Key"u8))
            {
                return SyncJsonProperty.Key;
            }

            if (reader.ValueTextEquals("Value"u8))
            {
                return SyncJsonProperty.Value;
            }

            return reader.ValueTextEquals("Deleted"u8) ? SyncJsonProperty.Deleted : SyncJsonProperty.Unknown;
        }

        /// <summary>Reads the legacy object fields.</summary>
        /// <param name="reader">Source tokens.</param>
        /// <returns>The decoded change.</returns>
        /// <exception cref="JsonException">The payload is not an object.</exception>
        private static SyncChange ReadCore(ref Utf8JsonReader reader)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                throw new JsonException("A sync change must be an object.");
            }

            Guid replica = default;
            long sequence = default;
            long clock = default;
            string key = null!;
            string? value = null;
            var deleted = false;
            _ = reader.Read();
            while (reader.TokenType != JsonTokenType.EndObject)
            {
                var property = Property(ref reader);
                _ = reader.Read();
                switch (property)
                {
                    case SyncJsonProperty.Replica:
                    {
                        replica = reader.GetGuid();
                        break;
                    }

                    case SyncJsonProperty.Sequence:
                    {
                        sequence = reader.GetInt64();
                        break;
                    }

                    case SyncJsonProperty.Clock:
                    {
                        clock = reader.GetInt64();
                        break;
                    }

                    case SyncJsonProperty.Key:
                    {
                        key = reader.GetString()!;
                        break;
                    }

                    case SyncJsonProperty.Value:
                    {
                        value = reader.GetString();
                        break;
                    }

                    case SyncJsonProperty.Deleted:
                    {
                        deleted = reader.GetBoolean();
                        break;
                    }

                    default:
                    {
                        reader.Skip();
                        break;
                    }
                }

                _ = reader.Read();
            }

            return new(replica, sequence, clock, key, value, deleted);
        }
    }

    /// <summary>Reads and writes retained changes without reflection metadata.</summary>
    private sealed class ChangeArrayConverter : JsonConverter<SyncChange[]>
    {
        /// <inheritdoc/>
        public override SyncChange[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                throw new JsonException("Sync changes must be an array.");
            }

            var changes = new List<SyncChange>();
            _ = reader.Read();
            while (reader.TokenType != JsonTokenType.EndArray)
            {
                changes.Add(JsonSerializer.Deserialize(ref reader, Default.SyncChange)!);
                _ = reader.Read();
            }

            return [.. changes];
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, SyncChange[] value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var change in value)
            {
                JsonSerializer.Serialize(writer, change, Default.SyncChange);
            }

            writer.WriteEndArray();
        }
    }

    /// <summary>Reads and writes the durable identity format.</summary>
    private sealed class ReplicaArrayConverter : JsonConverter<SyncReplica[]>
    {
        /// <inheritdoc/>
        public override SyncReplica[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var replicas = new List<SyncReplica>();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                replicas.Add(element.ValueKind == JsonValueKind.Null ? null! : new(element.TryGetProperty("Id", out var id) ? id.GetGuid() : default));
            }

            return [.. replicas];
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, SyncReplica[] value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var replica in value)
            {
                if (replica is null)
                {
                    writer.WriteNullValue();
                }
                else
                {
                    writer.WriteStartObject();
                    writer.WriteString("Id", replica.Id);
                    writer.WriteEndObject();
                }
            }

            writer.WriteEndArray();
        }
    }
}
