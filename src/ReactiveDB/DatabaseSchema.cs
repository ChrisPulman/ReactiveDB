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

    /// <summary>Immutable extension codecs captured when a database is opened.</summary>
    private readonly ImmutableDictionary<string, ExtensionCodec> _codecs;

    /// <summary>Initializes a new instance of the <see cref="DatabaseSchema"/> class.</summary>
    public DatabaseSchema()
        : this(ImmutableDictionary.Create<string, Codec>(StringComparer.OrdinalIgnoreCase), SqlExtensionTypes.None)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseSchema"/> class with a binding map.</summary>
    /// <param name="tables">Table codecs.</param>
    /// <param name="codecs">Extension codecs.</param>
    private DatabaseSchema(ImmutableDictionary<string, Codec> tables, ImmutableDictionary<string, ExtensionCodec> codecs)
    {
        _tables = tables;
        _codecs = codecs;
    }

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
        return new(_tables.Add(definition.Name, codec), _codecs);
    }

    /// <summary>Returns a new schema that includes a codec for one application-defined SQL type.</summary>
    /// <param name="codec">Codec whose name is the SQL type name.</param>
    /// <returns>The extended schema. Pass it to <see cref="DatabaseFile.OpenAsync(string, DatabaseSchema, CancellationToken)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="codec"/> is null.</exception>
    /// <exception cref="ArgumentException">A codec with the same name is already registered.</exception>
    /// <remarks>
    /// A database opens without the codecs that its stored values need. Reading such a value then fails with
    /// <see cref="ExtensionCodecUnavailableException"/>, and its stored bytes are kept.
    /// </remarks>
    public DatabaseSchema RegisterCodec(ExtensionCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        return _codecs.ContainsKey(codec.Name)
            ? throw new ArgumentException($"A codec named '{codec.Name}' is already registered.", nameof(codec))
            : new(_tables, _codecs.Add(codec.Name, codec));
    }

    /// <summary>Creates the state of a new database that knows the registered extension types.</summary>
    /// <returns>Empty snapshot before the first commit.</returns>
    internal DatabaseSnapshot CreateSnapshot() =>
        new(0, ImmutableDictionary.Create<string, ITableState>(StringComparer.OrdinalIgnoreCase), randomState: new SqlExtensionTypes(_codecs).Attach(new()));

    /// <summary>Serializes a consistent catalog to a JSON array, using the oldest payload version that can hold it.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="snapshot">Committed database state.</param>
    /// <param name="cancellationToken">Stops the operation before replacement.</param>
    internal void Write(Utf8JsonWriter writer, DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        writer.WriteStartArray();
        writer.WriteStringValue(CheckpointFormat(snapshot));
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
        writer.WriteStringValue(JournalFormat(transaction.Basis, after));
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

    /// <summary>Selects the oldest format that can store the checkpoint declarations.</summary>
    /// <param name="snapshot">Committed catalog.</param>
    /// <returns>Checkpoint format tag.</returns>
    private static string CheckpointFormat(DatabaseSnapshot snapshot)
    {
        if (!snapshot.Definitions.ExtensionObjects.IsEmpty)
        {
            return RecoveryFraming.ExtensionCheckpoint;
        }

        if (!snapshot.Definitions.Security.IsEmpty)
        {
            return RecoveryFraming.SecurityCheckpoint;
        }

        if (HasMethodIndexes(snapshot))
        {
            return RecoveryFraming.IndexCheckpoint;
        }

        if (HasQuotedNames(snapshot))
        {
            return RecoveryFraming.NameCheckpoint;
        }

        if (HasSqlTables(snapshot))
        {
            return RecoveryFraming.ObjectCheckpoint;
        }

        if (!snapshot.Definitions.Types.IsEmpty)
        {
            return RecoveryFraming.TypeCheckpoint;
        }

        return HasGenerated(snapshot) ? RecoveryFraming.DeclarationCheckpoint : RecoveryFraming.ZoneCheckpoint;
    }

    /// <summary>Selects the oldest format that can store both sides of a journal change.</summary>
    /// <param name="before">Previous catalog.</param>
    /// <param name="after">Committed catalog.</param>
    /// <returns>Journal format tag.</returns>
    private static string JournalFormat(DatabaseSnapshot before, DatabaseSnapshot after)
    {
        if (!before.Definitions.ExtensionObjects.IsEmpty || !after.Definitions.ExtensionObjects.IsEmpty)
        {
            return RecoveryFraming.ExtensionJournal;
        }

        if (!before.Definitions.Security.IsEmpty || !after.Definitions.Security.IsEmpty)
        {
            return RecoveryFraming.SecurityJournal;
        }

        if (HasMethodIndexes(before) || HasMethodIndexes(after))
        {
            return RecoveryFraming.IndexJournal;
        }

        return HasQuotedNames(before) || HasQuotedNames(after) ? RecoveryFraming.NameJournal : UnquotedJournalFormat(before, after);
    }

    /// <summary>Selects the oldest format for a change without quoted names or access methods.</summary>
    /// <param name="before">Previous catalog.</param>
    /// <param name="after">Committed catalog.</param>
    /// <returns>Journal format tag.</returns>
    private static string UnquotedJournalFormat(DatabaseSnapshot before, DatabaseSnapshot after)
    {
        if (HasSqlTables(before) || HasSqlTables(after))
        {
            return RecoveryFraming.ObjectJournal;
        }

        if (!before.Definitions.Types.IsEmpty || !after.Definitions.Types.IsEmpty)
        {
            return RecoveryFraming.TypeJournal;
        }

        return HasGenerated(before) || HasGenerated(after) ? RecoveryFraming.DeclarationJournal : RecoveryFraming.ZoneJournal;
    }

    /// <summary>Finds indexes that only readers of the newest format can maintain.</summary>
    /// <param name="snapshot">Catalog to store.</param>
    /// <returns>Whether a persistent table has a spatial, vector or collated index.</returns>
    private static bool HasMethodIndexes(DatabaseSnapshot snapshot)
    {
        foreach (var (name, entry) in snapshot.Tables)
        {
            if (entry is SqlTable { Methods.Length: > 0 } && !SqlSchemaNames.IsTemporary(name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds names that only readers with quoted-name support can use.</summary>
    /// <param name="snapshot">Catalog to store.</param>
    /// <returns>Whether a persistent schema, relation, column, constraint or index has an encoded name.</returns>
    private static bool HasQuotedNames(DatabaseSnapshot snapshot)
    {
        foreach (var schema in snapshot.Definitions.Schemas)
        {
            if (SqlQuotedNames.IsEncoded(schema))
            {
                return true;
            }
        }

        foreach (var (name, entry) in snapshot.Tables)
        {
            if (!SqlSchemaNames.IsTemporary(name) && (name.Contains(SqlQuotedNames.Prefix, StringComparison.Ordinal) || UsesQuotedNames(entry)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds encoded names inside one relation.</summary>
    /// <param name="entry">Stored relation.</param>
    /// <returns>Whether the relation needs quoted-name support.</returns>
    private static bool UsesQuotedNames(ITableState entry) => entry switch
    {
        SqlTable table => table.UsesQuotedNames,
        SqlView view => view.QualifiesQuotedNames,
        _ => false,
    };

    /// <summary>Checks whether durable SQL tables require persisted catalog identities.</summary>
    /// <param name="snapshot">Catalog to inspect.</param>
    /// <returns>Whether the catalog includes durable SQL tables.</returns>
    private static bool HasSqlTables(DatabaseSnapshot snapshot)
    {
        foreach (var pair in snapshot.Tables)
        {
            if (!SqlSchemaNames.IsTemporary(pair.Key) && pair.Value is SqlTable { PersistObjectId: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks whether legacy SQL table declarations contain generated cells.</summary>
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
        var foreign = RecoveryFraming.Foreign(root, false);
        var types = new SqlExtensionTypes(_codecs);
        using var scope = types.Enter();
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

            using var limits = SqlStatementLimits.EnterSchema();
            using var named = SqlNamedType.Enter(definitions);
            tables.Add(name, entry[1].ValueKind switch
            {
                JsonValueKind.Array => SqlView.Read(entry[1]),
                JsonValueKind.String => SqlTableStorage.Read(entry, foreign, cancellationToken),
                _ => Resolve(name).Read(entry, cancellationToken),
            });
        }

        return new(root[1].GetInt64(), tables.ToImmutable(), identity, types.Attach(new())) { Sequences = sequences, Definitions = definitions };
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

        var foreign = RecoveryFraming.Foreign(root, true);
        var types = before.RandomState.Types ?? new(_codecs);
        using var scope = types.Enter();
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

            using var limits = SqlStatementLimits.EnterSchema();
            using var named = SqlNamedType.Enter(definitions);
            tables[name] = entry[1].ValueKind switch
            {
                JsonValueKind.String => SqlTableStorage.Read(entry, foreign, cancellationToken),
                JsonValueKind.Array => SqlView.Read(entry[1]),
                JsonValueKind.Null => SqlTableStorage.Apply(entry, (SqlTable)tables[name], foreign, cancellationToken),
                _ => ReplayTyped(name, entry, tables, cancellationToken),
            };
        }

        return new(before.Version + 1, tables.ToImmutable(), root[commitIndex].GetGuid(), types.Attach(before.RandomState)) { Sequences = sequences, Definitions = definitions };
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
