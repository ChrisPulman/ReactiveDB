// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Combines a runtime SQL schema with the same immutable index used by typed tables.</summary>
/// <param name="layout">Column and constraint bindings.</param>
/// <param name="table">Index owning this version.</param>
/// <param name="identity">Existing catalog identity for a fork or recovered table.</param>
internal sealed partial class SqlTable(SqlLayout layout, Table<object, SqlRecord> table, long? identity = null) : ITableState
{
    /// <summary>Initializes a new instance of the <see cref="SqlTable"/> class.</summary>
    /// <param name="declaration">Column definitions.</param>
    internal SqlTable(string declaration)
        : this(new SqlLayout(declaration), new Table<object, SqlRecord>(static row => row.Key))
    {
    }

    /// <summary>Gets or sets the durable catalog object identity.</summary>
    internal long ObjectId { get; set; } = identity ?? CreateObjectId();

    /// <summary>Gets or sets whether the identity has a durable payload representation.</summary>
    internal bool PersistObjectId { get; set; } = true;

    /// <summary>Gets a value indicating whether the table only describes an external source.</summary>
    internal bool ReadOnly { get; init; }

    /// <summary>Gets the declared SQL schema.</summary>
    internal SqlLayout Layout { get; } = layout;

    /// <summary>Gets the cumulative journal keys for this transaction.</summary>
    internal ConcurrentDictionary<object, byte>? Changes { get; } = table.ChangedKeys;

    /// <summary>Gets the indexed data.</summary>
    internal Table<object, SqlRecord> Data { get; private set; } = table;

    /// <summary>Gets the unique indexes for the current row version.</summary>
    internal SqlUniqueIndex[] Indexes { get; private set; } = layout.EmptyIndexes;

    /// <summary>Gets a value indicating whether a keyed query can avoid scanning.</summary>
    internal bool HasIndexes => Layout.Positions.Length != 0 || Indexes.Length != 0 || Lookups.Length != 0;

    /// <summary>Gets a value indicating whether a column, constraint or index name needs quotes. Spatial, vector and collated indexes select a newer format themselves.</summary>
    internal bool UsesQuotedNames => Layout.Declaration.Contains(SqlQuotedNames.Prefix, StringComparison.Ordinal)
        || Array.Exists(Indexes, static index => index.Name is { } name && SqlQuotedNames.IsEncoded(name))
        || Array.Exists(Lookups, static lookup => SqlQuotedNames.IsEncoded(lookup.Projection.Name!));

    /// <summary>Gets the non-unique lookup indexes.</summary>
    internal SqlLookupIndex[] Lookups { get; private set; } = [];

    /// <summary>Gets the rows whose generated values and indexes recovery has not built yet, or null.</summary>
    internal SqlDeferredRows? Deferred { get; init; }

    /// <summary>Gets a value indicating whether this transaction changed index declarations.</summary>
    internal bool IndexesChanged { get; private set; }

    /// <inheritdoc/>
    IEnumerable<string> ITableState.ColumnNames => Layout.Selectors.Keys;

    /// <inheritdoc/>
    long? ITableState.RowCount => Data.Current.Rows.Count;

    /// <inheritdoc/>
    bool ITableState.CanInsert => !ReadOnly;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    int ITableState.SerializationWork(bool journal) => ((ITableState)Data).SerializationWork(journal);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ITableState ITableState.Fork(bool trackChanges) =>
        new SqlTable(Layout, (Table<object, SqlRecord>)((ITableState)Data).Fork(trackChanges), ObjectId)
        { PersistObjectId = PersistObjectId, Indexes = Indexes, Lookups = Lookups, FullText = FullText, FullTextIndex = FullTextIndex, Methods = Methods };

    /// <inheritdoc/>
    ITableState ITableState.ForkStaged()
    {
        var copy = new SqlTable(Layout, (Table<object, SqlRecord>)((ITableState)Data).Fork(Changes is not null), ObjectId)
        {
            PersistObjectId = PersistObjectId,
            Indexes = Indexes,
            Lookups = Lookups,
            FullText = FullText,
            FullTextIndex = FullTextIndex,
            Methods = Methods,
            IndexesChanged = IndexesChanged,
        };
        if (Changes is { } changes)
        {
            foreach (var pair in changes)
            {
                _ = copy.Changes!.TryAdd(pair.Key, 0);
            }
        }

        return copy;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    SqlResult ISqlSource.Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) =>
        QueryProjection(statement, cancellationToken);

    /// <summary>Binds a projection directly to the physical scan, retaining indexes and vectorization.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <param name="queries">Optional scoped projection bindings.</param>
    /// <returns>The projected table rows.</returns>
    internal SqlResult QueryProjection(Match statement, CancellationToken cancellationToken, SqlSubqueries? queries = null)
    {
        var pointLookup = false;
        var source = SqlVectorScan.Read(this, statement, cancellationToken) ?? SqlIndexScan.Read(this, statement, cancellationToken, out pointLookup);
        var result = SqlExtensions.Bind(source, statement, Layout.Selectors, cancellationToken, queries: queries, scan: (Layout, pointLookup));
        return Methods.Length == 0 || !SqlVirtualColumns.Bare(statement) ? result : result with { Origin = result.Origin! with { Table = this } };
    }

    /// <inheritdoc/>
    ValueTask<long> ITableState.ExecuteAsync(Match command, SqlWriteContext context, List<Row>? output, CancellationToken token)
    {
        var projection = output is null ? null : new SqlReturning<SqlRecord>(command, Layout.Selectors, output, context.Transaction.Started);
        return Indexes.Length == 0 && Lookups.Length == 0 && Methods.Length == 0 && FullText is null && !context.Transaction.Related(command.Groups[SqlCommand.TableGroup].ValueSpan)
            ? Writer(command, context, Data, projection).ExecuteAsync(command, context, token)
            : ExecuteIndexedAsync(command, context, projection, token);
    }

    /// <summary>Shares row and index snapshots across metadata-only changes.</summary>
    /// <param name="schema">Replacement layout with identical storage offsets.</param>
    /// <returns>Detached table requiring a full journal record.</returns>
    internal SqlTable Rebind(SqlLayout schema)
    {
        schema.ContinueSequence(Layout);
        var rebound = new SqlTable(schema, (Table<object, SqlRecord>)((ITableState)Data).Fork(false), ObjectId)
        {
            PersistObjectId = PersistObjectId,
            Indexes = Array.ConvertAll(Indexes, index => index.Rebind(schema)),
            Lookups = Array.ConvertAll(Lookups, lookup => lookup with { Projection = lookup.Projection.Rebind(schema) }),
            Methods = Array.ConvertAll(Methods, method => method.Rebind(schema)),
        };
        rebound.SetFullText(FullText, CancellationToken.None);
        return rebound;
    }

    /// <summary>Registers standalone index names for catalog operations.</summary>
    /// <param name="owners">Name map.</param>
    /// <param name="name">Owning table.</param>
    internal void Register(Dictionary<string, string> owners, string name)
    {
        for (var index = Layout.EmptyIndexes.Length; index < Indexes.Length; index++)
        {
            owners.Add(Indexes[index].Name!, name);
        }

        foreach (var lookup in Lookups)
        {
            owners.Add(lookup.Projection.Name!, name);
        }

        foreach (var method in Methods)
        {
            owners.Add(method.Definition.Name, name);
        }
    }

    /// <summary>Builds a complete index before exposing the declaration.</summary>
    /// <param name="name">Index identifier.</param>
    /// <param name="columns">Column order.</param>
    /// <param name="unique">Whether duplicates must be rejected.</param>
    /// <param name="token">Build cancellation.</param>
    /// <param name="guard">Optional partial index predicate.</param>
    internal void AddIndex(string name, string[] columns, bool unique, CancellationToken token, SqlIndexGuard? guard = null)
    {
        var projection = new SqlUniqueIndex(columns, Layout, name, guard);
        var rows = Data.Current.Rows;
        var keys = ((IDictionary<object, SqlRecord>)rows).Keys;
        if (unique)
        {
            Indexes = [.. Indexes, projection.Apply(ImmutableDictionary<object, SqlRecord>.Empty, rows, keys, token)];
        }
        else
        {
            Lookups = [.. Lookups, new SqlLookupIndex(projection).Apply(ImmutableDictionary<object, SqlRecord>.Empty, rows, keys, token)];
        }

        IndexesChanged = true;
    }

    /// <summary>Detaches a standalone index from this version.</summary>
    /// <param name="name">Known index name.</param>
    internal void DropIndex(string name)
    {
        var position = Array.FindIndex(Indexes, item => name.Equals(item.Name, StringComparison.OrdinalIgnoreCase));
        if (position >= 0)
        {
            Indexes = [.. Indexes.AsSpan(0, position), .. Indexes.AsSpan(position + 1)];
        }
        else if (Array.FindIndex(Methods, item => name.Equals(item.Definition.Name, StringComparison.OrdinalIgnoreCase)) is >= 0 and var method)
        {
            Methods = [.. Methods.AsSpan(0, method), .. Methods.AsSpan(method + 1)];
        }
        else
        {
            position = Array.FindIndex(Lookups, item => name.Equals(item.Projection.Name, StringComparison.OrdinalIgnoreCase));
            Lookups = [.. Lookups.AsSpan(0, position), .. Lookups.AsSpan(position + 1)];
        }

        IndexesChanged = true;
    }

    /// <summary>Reconstructs index ownership from a checkpoint or a verified journal delta.</summary>
    /// <param name="previous">Prior version for delta replay.</param>
    /// <param name="keys">Modified keys or all keys for a complete record.</param>
    /// <param name="token">Recovery cancellation.</param>
    internal void RecoverIndexes(SqlTable? previous, ICollection<object> keys, CancellationToken token)
    {
        var before = previous?.Data.Current.Rows ?? ImmutableDictionary<object, SqlRecord>.Empty;
        var source = previous ?? this;
        Indexes = Apply(source.Indexes, before, Data.Current.Rows, keys, token);
        Lookups = SqlLookupIndex.Update(source.Lookups, before, Data.Current.Rows, keys, token);
        Methods = SqlMethodIndex.Update(source.Methods, before, Data.Current.Rows, keys, token);
        if (previous?.FullText is not { } definition)
        {
            return;
        }

        FullTextIndex = definition.Apply(previous.FullTextIndex!, Layout, before, Data.Current.Rows, keys, token);
        FullText = definition;
    }

    /// <summary>Creates a positive catalog identity.</summary>
    /// <returns>Random positive identifier.</returns>
    private static long CreateObjectId()
    {
        const long mask = 0x3FFFFFFFFFFFFFFF;
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        System.Security.Cryptography.RandomNumberGenerator.Fill(bytes);
        return (System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(bytes) & mask) + 1;
    }

    /// <summary>Builds a private index set without mutating any committed index.</summary>
    /// <param name="indexes">Previous unique indexes.</param>
    /// <param name="before">Original primary index.</param>
    /// <param name="after">Candidate primary index.</param>
    /// <param name="keys">Touched row identities.</param>
    /// <param name="token">Operation cancellation.</param>
    /// <returns>New immutable indexes.</returns>
    private static SqlUniqueIndex[] Apply(
        SqlUniqueIndex[] indexes,
        ImmutableDictionary<object, SqlRecord> before,
        ImmutableDictionary<object, SqlRecord> after,
        ICollection<object> keys,
        CancellationToken token)
    {
        var result = new SqlUniqueIndex[indexes.Length];
        for (var index = 0; index < indexes.Length; index++)
        {
            result[index] = indexes[index].Apply(before, after, keys, token);
        }

        return result;
    }

    /// <summary>Creates a writer for the supplied index version.</summary>
    /// <param name="command">Parsed SQL.</param>
    /// <param name="context">Statement inputs and transaction.</param>
    /// <param name="destination">Statement destination.</param>
    /// <param name="projection">Optional result projection.</param>
    /// <param name="conflict">Optional secondary conflict lookup.</param>
    /// <returns>Bound SQL writer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private SqlWriter<object, SqlRecord> Writer(
        Match command,
        SqlWriteContext context,
        Table<object, SqlRecord> destination,
        SqlReturning<SqlRecord>? projection,
        SqlIndexConflict? conflict = null) =>
        new(
            destination,
            Layout.Selectors,
            static row => row.Key,
            command.ValueSpan.TrimStart().StartsWith("DELETE", StringComparison.OrdinalIgnoreCase) ? null : Factory(context),
            Layout.KeyColumns,
            projection,
            (Layout.Defaults, conflict, Layout.GeneratedNames, Layout.Stored));

    /// <summary>Binds the row constructor of a statement that adds or replaces rows. A delete needs none.</summary>
    /// <param name="context">Staged catalog.</param>
    /// <returns>Row constructor.</returns>
    private Func<Row, SqlRecord> Factory(SqlWriteContext context)
    {
        var transaction = context.Transaction;
        var source = context.Input;
        return input => Layout.Create(input, transaction, source?.NextRecord() ?? 0);
    }

    /// <summary>Publishes a statement to the transaction only after all constraints pass.</summary>
    /// <param name="command">Parsed SQL.</param>
    /// <param name="context">Staged catalog.</param>
    /// <param name="projection">Optional result projection.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of accepted changes.</returns>
    private async ValueTask<long> ExecuteIndexedAsync(Match command, SqlWriteContext context, SqlReturning<SqlRecord>? projection, CancellationToken token)
    {
        var keys = new HashSet<object>();
        var candidate = Data.Stage(keys);
        var conflict = Indexes.Length == 0 ? null : SqlIndexConflict.Bind(command.Groups, Layout, Data.Current.Rows, Indexes);
        var count = await Writer(command, context, candidate, projection, conflict).ExecuteAsync(command, context, token).ConfigureAwait(false);
        var indexes = Apply(Indexes, Data.Current.Rows, candidate.Current.Rows, keys, token);
        var lookups = SqlLookupIndex.Update(Lookups, Data.Current.Rows, candidate.Current.Rows, keys, token);
        var methods = SqlMethodIndex.Update(Methods, Data.Current.Rows, candidate.Current.Rows, keys, token);
        var fullText = FullText?.Apply(FullTextIndex!, Layout, Data.Current.Rows, candidate.Current.Rows, keys, token);
        if (!context.Transaction.Relations.IsEmpty)
        {
            var after = new SqlTable(Layout, candidate, ObjectId)
            {
                PersistObjectId = PersistObjectId,
                Indexes = indexes,
                Lookups = lookups,
                FullText = FullText,
                FullTextIndex = fullText,
                Methods = methods,
            };
            context.Transaction.Relations = SqlRelations.Apply(context.Transaction, command.Groups[SqlCommand.TableGroup].Value, this, after, keys, token);
        }

        foreach (var key in keys)
        {
            _ = Changes?.TryAdd(key, 0);
        }

        Lookups = lookups;
        Data = candidate;
        Indexes = indexes;
        Methods = methods;
        FullTextIndex = fullText;
        return count;
    }
}
