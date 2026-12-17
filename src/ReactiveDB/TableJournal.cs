// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ReactiveDB;

/// <summary>Encodes and replays changes using the same generated row codec as the checkpoint.</summary>
/// <typeparam name="TKey">Primary key type.</typeparam>
/// <typeparam name="TRow">Stored value type.</typeparam>
internal static class TableJournal<TKey, TRow>
    where TKey : notnull
{
    /// <summary>Records each touched key at most once. Deletions carry the original row so no key serializer is required.</summary>
    /// <param name="writer">Journal output.</param>
    /// <param name="staged">Transaction-local change tracking.</param>
    /// <param name="frozen">Final table snapshot.</param>
    /// <param name="previous">Table before the transaction.</param>
    /// <param name="metadata">Source-generated array metadata.</param>
    /// <param name="token">Cancels materialization.</param>
    internal static void Append(
        Utf8JsonWriter writer,
        ITableState staged,
        ITableState frozen,
        ITableState? previous,
        JsonTypeInfo<TRow[]> metadata,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var after = ((Table<TKey, TRow>)frozen).Current;
        writer.WriteNumberValue(after.Version);
        var changes = ((Table<TKey, TRow>)staged).ChangedKeys;
        if (changes is null)
        {
            TableCheckpointCodec.Write(writer, TableStorage.CopyRows(after, token), metadata, token);
            return;
        }

        var before = ((Table<TKey, TRow>)previous!).Current;
        var upserts = new List<TRow>();
        var deletes = new List<TRow>();
        foreach (var pair in changes)
        {
            token.ThrowIfCancellationRequested();
            if (after.Rows.TryGetValue(pair.Key, out var value))
            {
                upserts.Add(value);
            }
            else if (before.Rows.TryGetValue(pair.Key, out var removed))
            {
                deletes.Add(removed);
            }
        }

        TableCheckpointCodec.Write(writer, upserts.ToArray(), metadata, token);
        token.ThrowIfCancellationRequested();
        TableCheckpointCodec.Write(writer, deletes.ToArray(), metadata, token);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Rebuilds only changed branches of the primary index.</summary>
    /// <param name="entry">Per-table change record.</param>
    /// <param name="previous">Recovered table before replay.</param>
    /// <param name="definition">Table binding.</param>
    /// <param name="metadata">Array codec.</param>
    /// <param name="token">Cancels index changes.</param>
    /// <returns>Reconstructed table with the persisted version.</returns>
    /// <exception cref="InvalidDataException">The delta record has invalid framing or version data.</exception>
    internal static ITableState Apply(JsonElement entry, ITableState previous, TableDefinition<TKey, TRow> definition, JsonTypeInfo<TRow[]> metadata, CancellationToken token)
    {
        const int upserts = 2;
        const int deletions = 3;
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(metadata);
        token.ThrowIfCancellationRequested();
        const int recordSize = 4;
        if (entry.ValueKind != JsonValueKind.Array || entry.GetArrayLength() != recordSize
            || entry[1].ValueKind != JsonValueKind.Number || !entry[1].TryGetInt64(out var version) || version < 0
            || entry[upserts].ValueKind != JsonValueKind.Array || entry[deletions].ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Malformed table journal record.");
        }

        TRow[] removedRows;
        TRow[] insertedRows;
        try
        {
            removedRows = TableCheckpointCodec.Read(entry[deletions], metadata, token)!;
            token.ThrowIfCancellationRequested();
            insertedRows = TableCheckpointCodec.Read(entry[upserts], metadata, token)!;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Malformed table journal rows.", exception);
        }

        token.ThrowIfCancellationRequested();
        var rows = ((Table<TKey, TRow>)previous).Current.Rows.ToBuilder();
        foreach (var deleted in removedRows)
        {
            token.ThrowIfCancellationRequested();
            _ = rows.Remove(definition.KeySelector(deleted));
        }

        foreach (var row in insertedRows)
        {
            token.ThrowIfCancellationRequested();
            rows[definition.KeySelector(row)] = row;
        }

        token.ThrowIfCancellationRequested();
        return new Table<TKey, TRow>(definition, new(version, rows.ToImmutable()));
    }
}
