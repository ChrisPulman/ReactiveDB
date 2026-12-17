// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ReactiveDB;

/// <summary>Polls cancellation between checkpoint row codecs without changing custom array contracts.</summary>
internal static class TableCheckpointCodec
{
    /// <summary>Writes generated array metadata one row at a time.</summary>
    /// <typeparam name="TRow">Stored value type.</typeparam>
    /// <param name="writer">Output writer.</param>
    /// <param name="rows">Captured rows.</param>
    /// <param name="metadata">Registered array contract.</param>
    /// <param name="token">Cancellation before each callback.</param>
    internal static void Write<TRow>(Utf8JsonWriter writer, TRow[] rows, JsonTypeInfo<TRow[]> metadata, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(metadata);
        token.ThrowIfCancellationRequested();
        if (metadata.Kind == JsonTypeInfoKind.Enumerable && token.CanBeCanceled && metadata.Options.ReferenceHandler is null)
        {
#if NET11_0_OR_GREATER
            var rowMetadata = metadata.Options.GetTypeInfo<TRow>();
#else
            var rowMetadata = (JsonTypeInfo<TRow>)metadata.Options.GetTypeInfo(typeof(TRow));
#endif
            writer.WriteStartArray();
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                JsonSerializer.Serialize(writer, row, rowMetadata);
            }

            writer.WriteEndArray();
        }
        else
        {
            JsonSerializer.Serialize(writer, rows, metadata);
        }

        token.ThrowIfCancellationRequested();
    }

    /// <summary>Reads generated array metadata one row at a time.</summary>
    /// <typeparam name="TRow">Stored value type.</typeparam>
    /// <param name="element">Persisted row payload.</param>
    /// <param name="metadata">Registered array contract.</param>
    /// <param name="token">Cancellation before each callback.</param>
    /// <returns>Decoded rows, or null according to the registered contract.</returns>
    internal static TRow[]? Read<TRow>(JsonElement element, JsonTypeInfo<TRow[]> metadata, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        token.ThrowIfCancellationRequested();
        TRow[]? rows;
        if (metadata.Kind == JsonTypeInfoKind.Enumerable && token.CanBeCanceled && metadata.Options.ReferenceHandler is null && element.ValueKind == JsonValueKind.Array)
        {
#if NET11_0_OR_GREATER
            var rowMetadata = metadata.Options.GetTypeInfo<TRow>();
#else
            var rowMetadata = (JsonTypeInfo<TRow>)metadata.Options.GetTypeInfo(typeof(TRow));
#endif
            rows = new TRow[element.GetArrayLength()];
            var index = 0;
            foreach (var row in element.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                rows[index] = row.Deserialize(rowMetadata)!;
                index++;
            }
        }
        else
        {
            rows = element.Deserialize(metadata);
        }

        token.ThrowIfCancellationRequested();
        return rows;
    }
}
