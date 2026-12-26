// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ReactiveDB;

/// <summary>Maps persisted table names to source-generated codecs and index definitions.</summary>
[System.Diagnostics.DebuggerDisplay("Registered tables = {_tables.Count}")]
public sealed class DatabaseSchema
{
    /// <summary>Immutable bindings captured when a database is opened.</summary>
    private readonly ImmutableDictionary<string, Codec> _tables;

    /// <summary>Initializes a new instance of the <see cref="DatabaseSchema"/> class.</summary>
    public DatabaseSchema()
        : this(ImmutableDictionary.Create<string, Codec>(StringComparer.OrdinalIgnoreCase))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseSchema"/> class with a binding map.</summary>
    /// <param name="tables">Table codecs.</param>
    private DatabaseSchema(ImmutableDictionary<string, Codec> tables) => _tables = tables;

    /// <summary>Returns a new schema including the supplied table. Registration does not create a table.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Stored row type.</typeparam>
    /// <param name="definition">Name, key selector and SQL bindings for recovery.</param>
    /// <param name="metadata">Source-generated metadata for an array of rows.</param>
    /// <returns>The extended schema.</returns>
    public DatabaseSchema Register<TKey, TRow>(TableDefinition<TKey, TRow> definition, JsonTypeInfo<TRow[]> metadata)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(metadata);
        var codec = new Codec(
            (writer, state, token) => Encode(writer, (Table<TKey, TRow>)state, metadata, token),
            (element, token) => Decode(element, definition, metadata, token),
            (writer, staged, frozen, previous, token) => TableJournal<TKey, TRow>.Append(writer, staged, frozen, previous, metadata, token),
            (entry, previous, token) => TableJournal<TKey, TRow>.Apply(entry, previous, definition, metadata, token));
        return new(_tables.Add(definition.Name, codec));
    }

    /// <summary>Serializes a consistent catalog to a JSON array, using the oldest payload version that can hold it.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="snapshot">Committed database state.</param>
    /// <param name="cancellationToken">Stops the operation before replacement.</param>
    internal void Write(Utf8JsonWriter writer, DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        writer.WriteStartArray();
        writer.WriteStringValue(HasGenerated(snapshot) ? RecoveryFraming.DeclarationCheckpoint : RecoveryFraming.ZoneCheckpoint);
        writer.WriteNumberValue(snapshot.Version);
        writer.WriteStringValue(snapshot.CommitId);
        writer.WriteStringValue(SqlZoneRules.Version);
        SqlSequenceStorage.Write(writer, SqlSequence.Empty, snapshot.Sequences);
        SqlDefinitions.Write(writer, SqlDefinitions.Empty, snapshot.Definitions);
        foreach (var pair in snapshot.Tables)
        {
            if (SqlSchemaNames.IsTemporary(pair.Key))
            {
                continue;
            }

            writer.WriteStartArray();
            writer.WriteStringValue(pair.Key);
            if (pair.Value is SqlView view)
            {
                view.Write(writer);
            }
            else if (pair.Value is SqlTable sql)
            {
                SqlTableStorage.Write(writer, sql, null, null, cancellationToken);
            }
            else
            {
                Resolve(pair.Key).Write(writer, pair.Value, cancellationToken);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }

    /// <summary>Rebuilds an isolated set of indexes, preserving commit sequences.</summary>
    /// <param name="root">Validated checkpoint payload.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    /// <returns>The recovered snapshot.</returns>
    /// <exception cref="InvalidDataException">Unsupported or malformed checkpoint content.</exception>
    internal DatabaseSnapshot Read(JsonElement root, CancellationToken cancellationToken)
    {
        try
        {
            return ReadCore(root, cancellationToken);
        }
        catch (Exception exception) when (RecoveryContent.IsMalformed(exception))
        {
            throw RecoveryContent.Malformed(exception);
        }
    }

    /// <summary>Applies a single verified transaction to an isolated catalog.</summary>
    /// <param name="root">Segment payload.</param>
    /// <param name="before">Previous recovered version.</param>
    /// <param name="cancellationToken">Cancels replay.</param>
    /// <returns>The recovered state.</returns>
    /// <exception cref="InvalidDataException">The segment is malformed or does not follow the previous version.</exception>
    internal DatabaseSnapshot Replay(JsonElement root, DatabaseSnapshot before, CancellationToken cancellationToken)
    {
        try
        {
            return ReplayCore(root, before, cancellationToken);
        }
        catch (Exception exception) when (RecoveryContent.IsMalformed(exception))
        {
            throw RecoveryContent.Malformed(exception);
        }
    }

    /// <summary>Records changed rows, new tables and dropped names at a commit boundary, using the oldest payload version that can hold them.</summary>
    /// <param name="writer">Segment destination.</param>
    /// <param name="transaction">Original snapshot and tracked keys.</param>
    /// <param name="after">Frozen state being committed.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal void WriteChanges(Utf8JsonWriter writer, DatabaseTransaction transaction, DatabaseSnapshot after, CancellationToken cancellationToken)
    {
        var before = transaction.Basis.Tables;
        writer.WriteStartArray();
        writer.WriteStringValue(HasGenerated(after) || HasGenerated(transaction.Basis) ? RecoveryFraming.DeclarationJournal : RecoveryFraming.ZoneJournal);
        writer.WriteNumberValue(after.Version);
        writer.WriteStringValue(transaction.Basis.CommitId);
        writer.WriteStringValue(after.CommitId);
        writer.WriteStringValue(SqlZoneRules.Version);
        SqlSequenceStorage.Write(writer, transaction.Basis.Sequences, after.Sequences);
        SqlDefinitions.Write(writer, transaction.Basis.Definitions, after.Definitions);
        foreach (var original in before)
        {
            if (after.Tables.ContainsKey(original.Key) || SqlSchemaNames.IsTemporary(original.Key))
            {
                continue;
            }

            writer.WriteStartArray();
            writer.WriteStringValue(original.Key);
            writer.WriteEndArray();
        }

        foreach (var pair in transaction.Writes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (SqlSchemaNames.IsTemporary(pair.Key))
            {
                continue;
            }

            writer.WriteStartArray();
            writer.WriteStringValue(pair.Key);
            _ = before.TryGetValue(pair.Key, out var previous);
            var frozen = after.Tables[pair.Key];
            if (frozen is SqlView view)
            {
                view.Write(writer);
            }
            else if (frozen is SqlTable sql)
            {
                SqlTableStorage.Write(writer, sql, (SqlTable)pair.Value, previous, cancellationToken);
            }
            else
            {
                Resolve(pair.Key).Append(writer, pair.Value, frozen, previous, cancellationToken);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }

    /// <summary>Checks whether durable table declarations require the generated-column payload version.</summary>
    /// <param name="snapshot">Catalog to inspect.</param>
    /// <returns>Whether a persistent table declares generated cells.</returns>
    private static bool HasGenerated(DatabaseSnapshot snapshot)
    {
        foreach (var pair in snapshot.Tables)
        {
            if (!SqlSchemaNames.IsTemporary(pair.Key) && pair.Value is SqlTable { Layout.HasGenerated: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes the version and row array from a single table.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Immutable value type.</typeparam>
    /// <param name="writer">Checkpoint encoder.</param>
    /// <param name="table">Private committed table.</param>
    /// <param name="metadata">Generated array serializer.</param>
    /// <param name="cancellationToken">Cancels materialization.</param>
    private static void Encode<TKey, TRow>(Utf8JsonWriter writer, Table<TKey, TRow> table, JsonTypeInfo<TRow[]> metadata, CancellationToken cancellationToken)
        where TKey : notnull
    {
        var state = table.Current;
        writer.WriteNumberValue(state.Version);
        TableCheckpointCodec.Write(writer, TableStorage.CopyRows(state, cancellationToken), metadata, cancellationToken);
    }

    /// <summary>Recreates the primary key index using the registered selector.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Row value type.</typeparam>
    /// <param name="entry">Persisted table record.</param>
    /// <param name="definition">Index and SQL bindings.</param>
    /// <param name="metadata">Generated row metadata.</param>
    /// <param name="cancellationToken">Cancels index construction.</param>
    /// <returns>Isolated table.</returns>
    /// <exception cref="InvalidDataException">Missing row data or duplicate primary key.</exception>
    private static Table<TKey, TRow> Decode<TKey, TRow>(
        JsonElement entry,
        TableDefinition<TKey, TRow> definition,
        JsonTypeInfo<TRow[]> metadata,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        const int dataIndex = 2;
        var rows = TableCheckpointCodec.Read(entry[dataIndex], metadata, cancellationToken) ?? throw new InvalidDataException("Missing table rows.");
        var index = ImmutableDictionary.CreateBuilder<TKey, TRow>();
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!index.TryAdd(definition.KeySelector(row), row))
            {
                throw new InvalidDataException("Duplicate primary key during recovery.");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(definition, new(entry[1].GetInt64(), index.ToImmutable()));
    }

    /// <summary>Rebuilds an isolated set of indexes from checksum-verified content.</summary>
    /// <param name="root">Validated checkpoint payload.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    /// <returns>The recovered snapshot.</returns>
    /// <exception cref="InvalidDataException">Unsupported checkpoint format.</exception>
    private DatabaseSnapshot ReadCore(JsonElement root, CancellationToken cancellationToken)
    {
        var firstTable = RecoveryFraming.Validate(root, false, cancellationToken);
        const int identityIndex = 2;
        Guid identity;
        if (!root[0].ValueEquals(RecoveryFraming.LegacyCheckpoint))
        {
            identity = root[identityIndex].GetGuid();
        }
        else
        {
            const int identitySize = 16;
            var digest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(root.GetRawText()));
            identity = new(digest.AsSpan(0, identitySize));
        }

        var sequences = SqlSequence.Empty;
        var definitions = SqlDefinitions.Empty;
        var tables = ImmutableDictionary.CreateBuilder<string, ITableState>(StringComparer.OrdinalIgnoreCase);
        for (var index = firstTable; index < root.GetArrayLength(); index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = root[index];
            if (entry[0].ValueKind == JsonValueKind.Null)
            {
                sequences = SqlSequenceStorage.Read(entry, sequences);
                continue;
            }

            var name = entry[0].GetString()!;
            if (name.StartsWith('\0'))
            {
                definitions = definitions.Read(entry);
                continue;
            }

            tables.Add(name, entry[1].ValueKind switch
            {
                JsonValueKind.Array => SqlView.Read(entry[1]),
                JsonValueKind.String => SqlTableStorage.Read(entry, cancellationToken),
                _ => Resolve(name).Read(entry, cancellationToken),
            });
        }

        return new(root[1].GetInt64(), tables.ToImmutable(), identity) { Sequences = sequences, Definitions = definitions };
    }

    /// <summary>Applies a single checksum-verified transaction to an isolated catalog.</summary>
    /// <param name="root">Segment payload.</param>
    /// <param name="before">Previous recovered version.</param>
    /// <param name="cancellationToken">Cancels replay.</param>
    /// <returns>The recovered state.</returns>
    /// <exception cref="InvalidDataException">The segment does not follow the previous version.</exception>
    private DatabaseSnapshot ReplayCore(JsonElement root, DatabaseSnapshot before, CancellationToken cancellationToken)
    {
        var firstEntry = RecoveryFraming.Validate(root, true, cancellationToken);
        const int parentIndex = 2;
        const int commitIndex = 3;
        if (root[1].GetInt64() != before.Version + 1 || root[parentIndex].GetGuid() != before.CommitId)
        {
            throw new InvalidDataException("Unexpected journal version or parent commit.");
        }

        var sequences = before.Sequences;
        var definitions = before.Definitions;
        var tables = before.Tables.ToBuilder();
        for (var index = firstEntry; index < root.GetArrayLength(); index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = root[index];
            if (entry[0].ValueKind == JsonValueKind.Null)
            {
                sequences = SqlSequenceStorage.Read(entry, sequences);
                continue;
            }

            var name = entry[0].GetString()!;
            if (name.StartsWith('\0'))
            {
                definitions = definitions.Read(entry);
                continue;
            }

            if (entry.GetArrayLength() == 1)
            {
                _ = tables.Remove(name);
                continue;
            }

            tables[name] = entry[1].ValueKind switch
            {
                JsonValueKind.String => SqlTableStorage.Read(entry, cancellationToken),
                JsonValueKind.Array => SqlView.Read(entry[1]),
                JsonValueKind.Null => SqlTableStorage.Apply(entry, (SqlTable)tables[name], cancellationToken),
                _ => ReplayTyped(name, entry, tables, cancellationToken),
            };
        }

        return new(before.Version + 1, tables.ToImmutable(), root[commitIndex].GetGuid()) { Sequences = sequences, Definitions = definitions };
    }

    /// <summary>Resolves a typed entry by its registered codec.</summary>
    /// <param name="name">Registered table name.</param>
    /// <param name="entry">Replacement or delta.</param>
    /// <param name="tables">Current catalog.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Recovered table.</returns>
    private ITableState ReplayTyped(string name, JsonElement entry, ImmutableDictionary<string, ITableState>.Builder tables, CancellationToken token)
    {
        const int replacementSize = 3;
        var codec = Resolve(name);
        return entry.GetArrayLength() == replacementSize ? codec.Read(entry, token) : codec.Apply(entry, tables[name], token);
    }

    /// <summary>Finds a registered table codec by name.</summary>
    /// <param name="name">Table identifier.</param>
    /// <returns>Type-specific codec.</returns>
    /// <exception cref="InvalidOperationException">The schema has no matching registration.</exception>
    private Codec Resolve(string name) =>
        _tables.TryGetValue(name, out var codec) ? codec : throw RecoveryContent.Configuration(new InvalidOperationException($"Register table '{name}' before opening or committing the database."));

    /// <summary>Stores statically constructed delegates for one closed generic table.</summary>
    /// <param name="Write">Encodes table contents.</param>
    /// <param name="Read">Rebuilds index and bindings.</param>
    /// <param name="Append">Writes a set of changed rows.</param>
    /// <param name="Apply">Replays row changes.</param>
    private sealed record Codec(
        Action<Utf8JsonWriter, ITableState, CancellationToken> Write,
        Func<JsonElement, CancellationToken, ITableState> Read,
        Action<Utf8JsonWriter, ITableState, ITableState, ITableState?, CancellationToken> Append,
        Func<JsonElement, ITableState, CancellationToken, ITableState> Apply);
}
