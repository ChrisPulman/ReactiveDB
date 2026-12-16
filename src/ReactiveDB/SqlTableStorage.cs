// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Persists SQL schemas with replacement records and stores only touched keys in later journal entries.</summary>
internal static class SqlTableStorage
{
    /// <summary>Version following the name and declaration.</summary>
    private const int Version = 2;

    /// <summary>Complete rows or incremental upserts.</summary>
    private const int Rows = Version + 1;

    /// <summary>Original rows removed by the transaction.</summary>
    private const int Deletes = Rows + 1;

    /// <summary>Writes the declaration on creation and compaction, or a null marker for a delta.</summary>
    /// <param name="writer">Enclosing table record.</param>
    /// <param name="table">Committed candidate.</param>
    /// <param name="staged">Pending changes, absent during compaction.</param>
    /// <param name="previous">Baseline for deleted keys.</param>
    /// <param name="token">Serialization cancellation.</param>
    internal static void Write(Utf8JsonWriter writer, SqlTable table, SqlTable? staged, ITableState? previous, CancellationToken token)
    {
        var changes = staged?.Changes;
        var state = table.Data.Current;
        var hidden = table.Layout.KeyColumns.IsEmpty;
        if (changes is null)
        {
            writer.WriteStringValue(table.Layout.Declaration);
            writer.WriteNumberValue(state.Version);
            WriteRows(writer, state.Rows.Values, hidden, token);
            return;
        }

        writer.WriteNullValue();
        writer.WriteNumberValue(state.Version);
        var before = ((SqlTable)previous!).Data.Current.Rows;
        var removed = new List<SqlRecord>();
        writer.WriteStartArray();
        foreach (var pair in changes)
        {
            token.ThrowIfCancellationRequested();
            if (state.Rows.TryGetValue(pair.Key, out var row))
            {
                WriteRow(writer, row, hidden);
            }
            else if (before.TryGetValue(pair.Key, out var old))
            {
                removed.Add(old);
            }
        }

        writer.WriteEndArray();
        WriteRows(writer, removed, hidden, token);
    }

    /// <summary>Recreates a SQL table using only its stored schema.</summary>
    /// <param name="entry">Full table record.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Recovered table.</returns>
    internal static SqlTable Read(JsonElement entry, CancellationToken token)
    {
        var layout = new SqlLayout(entry[1].GetString()!);
        var rows = ImmutableDictionary.CreateBuilder<object, SqlRecord>();
        foreach (var item in entry[Rows].EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var row = ReadRow(item, layout);
            rows.Add(row.Key, row);
        }

        var result = Restore(entry, layout, rows);
        if (layout.EmptyIndexes.Length != 0)
        {
            result.RecoverIndexes(null, ((IDictionary<object, SqlRecord>)result.Data.Current.Rows).Keys, token);
        }

        return result;
    }

    /// <summary>Replays deletions and upserts against a recovered table.</summary>
    /// <param name="entry">Journal delta.</param>
    /// <param name="previous">Prior committed state.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Updated snapshot.</returns>
    internal static SqlTable Apply(JsonElement entry, SqlTable previous, CancellationToken token)
    {
        var rows = previous.Data.Current.Rows.ToBuilder();
        var keys = previous.Layout.EmptyIndexes.Length == 0 ? null : new HashSet<object>();
        foreach (var item in entry[Deletes].EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var key = ReadRow(item, previous.Layout).Key;
            _ = keys?.Add(key);
            _ = rows.Remove(key);
        }

        foreach (var item in entry[Rows].EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var row = ReadRow(item, previous.Layout);
            _ = keys?.Add(row.Key);
            rows[row.Key] = row;
        }

        var result = Restore(entry, previous.Layout, rows);
        if (keys is not null)
        {
            result.RecoverIndexes(previous, keys, token);
        }

        return result;
    }

    /// <summary>Writes a batch in declaration order.</summary>
    /// <param name="writer">Record destination.</param>
    /// <param name="rows">Records to encode.</param>
    /// <param name="hidden">Include the identity for a keyless row.</param>
    /// <param name="token">Serialization cancellation.</param>
    private static void WriteRows(Utf8JsonWriter writer, IEnumerable<SqlRecord> rows, bool hidden, CancellationToken token)
    {
        writer.WriteStartArray();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            WriteRow(writer, row, hidden);
        }

        writer.WriteEndArray();
    }

    /// <summary>Encodes invariant scalar text and preserves SQL nulls.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="row">Record to persist.</param>
    /// <param name="hidden">Include the identity for a keyless row.</param>
    private static void WriteRow(Utf8JsonWriter writer, SqlRecord row, bool hidden)
    {
        writer.WriteStartArray();
        if (hidden)
        {
            writer.WriteNumberValue((long)row.Key);
        }

        foreach (var value in row.Values)
        {
            writer.WriteStringValue(value is null ? null : SqlTemporal.Format(value));
        }

        writer.WriteEndArray();
    }

    /// <summary>Restores the hidden identity and revalidates the stored scalar values.</summary>
    /// <param name="item">One persisted row.</param>
    /// <param name="layout">Bound declaration.</param>
    /// <returns>Typed storage values.</returns>
    /// <exception cref="InvalidDataException">Malformed row width.</exception>
    private static SqlRecord ReadRow(JsonElement item, SqlLayout layout)
    {
        var hidden = layout.KeyColumns.IsEmpty;
        var values = new object?[layout.Columns.Length];
        if (item.GetArrayLength() != values.Length + (hidden ? 1 : 0))
        {
            throw new InvalidDataException("Stored row width does not match its table declaration.");
        }

        var cells = item.EnumerateArray();
        long? identity = null;
        if (hidden)
        {
            _ = cells.MoveNext();
            identity = cells.Current.GetInt64();
        }

        for (var index = 0; index < values.Length; index++)
        {
            _ = cells.MoveNext();
            values[index] = cells.Current.GetString();
        }

        return layout.Build(values, identity);
    }

    /// <summary>Attaches the recovered index to its original version.</summary>
    /// <param name="entry">Table record.</param>
    /// <param name="layout">SQL schema.</param>
    /// <param name="rows">Reconstructed index.</param>
    /// <returns>Isolated table.</returns>
    private static SqlTable Restore(JsonElement entry, SqlLayout layout, ImmutableDictionary<object, SqlRecord>.Builder rows)
    {
        var definition = new TableDefinition<object, SqlRecord>(entry[0].GetString()!, static row => row.Key);
        var data = new Table<object, SqlRecord>(definition, new(entry[Version].GetInt64(), rows.ToImmutable()));
        return new(layout, data);
    }
}
