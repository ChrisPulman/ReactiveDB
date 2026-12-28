// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Holds the stored cells of a table with generated columns that was written with another IANA release.</summary>
/// <param name="layout">Bound declaration.</param>
/// <remarks>
/// Generated values, keys and indexes can differ between releases, also in the versions that a journal passes through. Replay therefore
/// uses only stored cells. After the last journal segment, <see cref="SettleAsync"/> computes everything with the embedded release.
/// </remarks>
internal sealed class SqlDeferredRows(SqlLayout layout)
{
    /// <summary>Ordinary cells by an identity that no IANA release changes.</summary>
    private readonly Dictionary<object, object?[]> _rows = [];

    /// <summary>Whether the primary key must be computed.</summary>
    private readonly bool _computed = layout.HasGeneratedKey;

    /// <summary>Takes the rows of a table that was recovered with the embedded release.</summary>
    /// <param name="table">Complete table.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Rows that can follow a segment of another release.</returns>
    internal static SqlDeferredRows From(SqlTable table, CancellationToken token)
    {
        var result = new SqlDeferredRows(table.Layout);
        foreach (var pair in table.Data.Current.Rows)
        {
            token.ThrowIfCancellationRequested();
            result._rows.Add(result._computed ? result.Computed(pair.Value.Values) : pair.Key, pair.Value.Values);
        }

        return result;
    }

    /// <summary>Completes every deferred table of a recovered catalog.</summary>
    /// <param name="snapshot">Catalog after the last journal segment.</param>
    /// <param name="work">Shared recovery work budget.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>The same snapshot when no table was deferred, otherwise a catalog with complete tables.</returns>
    internal static async ValueTask<DatabaseSnapshot> SettleAsync(DatabaseSnapshot snapshot, RelationRecoveryWork work, CancellationToken token)
    {
        var tables = snapshot.Tables;
        foreach (var (name, entry) in snapshot.Tables)
        {
            if (entry is SqlTable { Deferred: { } rows } table)
            {
                tables = tables.SetItem(name, await rows.CompleteAsync(name, table, snapshot, work, token).ConfigureAwait(false));
            }
        }

        return ReferenceEquals(tables, snapshot.Tables) ? snapshot : new(snapshot.Version, tables, snapshot.CommitId, snapshot.RandomState)
        {
            Sequences = snapshot.Sequences,
            Definitions = snapshot.Definitions,
        };
    }

    /// <summary>Reads the rows of a complete table record.</summary>
    /// <param name="rows">Persisted rows.</param>
    /// <param name="token">Recovery cancellation.</param>
    internal void Load(JsonElement rows, CancellationToken token)
    {
        foreach (var item in rows.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var values = Read(item, out var identity);
            _rows.Add(identity, values);
        }
    }

    /// <summary>Replays the deletes and upserts of one journal delta.</summary>
    /// <param name="name">Displayed table name.</param>
    /// <param name="deletes">Removed rows, and both versions of replaced rows when the key depends on time zone rules.</param>
    /// <param name="upserts">New rows.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <exception cref="InvalidDataException">The delta does not tell which row an upsert replaced.</exception>
    internal void Apply(string name, JsonElement deletes, JsonElement upserts, CancellationToken token)
    {
        var listed = new HashSet<object>();
        foreach (var item in deletes.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            _ = Read(item, out var identity);
            _ = listed.Add(identity);
            _ = _rows.Remove(identity);
        }

        foreach (var item in upserts.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var values = Read(item, out var identity);
            if (_computed && layout.Zoned && !listed.Contains(identity) && !_rows.ContainsKey(identity))
            {
                throw new InvalidDataException(
                    $"The primary key of table '{name}' depends on time zone rules, and the journal was written with another IANA release by a version that does not record replaced rows. "
                    + "Open the database with the version that wrote it, run a checkpoint, and open it again.");
            }

            _rows[identity] = values;
        }
    }

    /// <summary>Computes generated values, keys and indexes with the embedded release.</summary>
    /// <param name="name">Stored relation name.</param>
    /// <param name="table">Deferred table.</param>
    /// <param name="snapshot">Catalog with the types of the declaration.</param>
    /// <param name="work">Shared recovery work budget.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Complete table.</returns>
    /// <exception cref="InvalidDataException">The rows violate the declaration with the embedded release.</exception>
    private async ValueTask<SqlTable> CompleteAsync(string name, SqlTable table, DatabaseSnapshot snapshot, RelationRecoveryWork work, CancellationToken token)
    {
        using var types = (snapshot.RandomState.Types ?? new(SqlExtensionTypes.None)).Enter();
        using var limits = SqlStatementLimits.EnterSchema();
        using var named = SqlNamedType.Enter(snapshot.Definitions);
        try
        {
            var rows = ImmutableDictionary.CreateBuilder<object, SqlRecord>();
            foreach (var (identity, values) in _rows)
            {
                await work.CheckpointAsync().ConfigureAwait(false);
                var row = layout.Complete((object?[])values.Clone(), identity as long?, true);
                rows.Add(row.Key, row);
            }

            return SqlTableStorage.Settle(name, table, rows.ToImmutable(), token);
        }
        catch (Exception error) when (RecoveryContent.IsMalformed(error))
        {
            throw new InvalidDataException(
                $"The rows of table '{SqlSchemaNames.Display(name)}' violate its declaration with the embedded IANA release {SqlZoneRules.Version}: {error.Message} "
                + "The file is unchanged. Open it with the version that wrote it, and change the rows or the constraint.",
                error);
        }
    }

    /// <summary>Reads the ordinary cells and the identity of one row.</summary>
    /// <param name="item">Persisted row.</param>
    /// <param name="identity">Identity that no IANA release changes.</param>
    /// <returns>Converted cells.</returns>
    private object?[] Read(JsonElement item, out object identity)
    {
        var values = SqlTableStorage.ReadCells(item, layout, out var hidden);
        identity = hidden ?? (_computed ? Computed(values) : layout.Key(values));
        return values;
    }

    /// <summary>Uses the computed key only when it does not depend on time zone rules.</summary>
    /// <param name="values">Converted cells.</param>
    /// <returns>Primary key, or the stored form of all cells.</returns>
    private object Computed(object?[] values) => layout.StableKey(values) ?? new StoredCells(SqlTableStorage.Cells(values, layout));

    /// <summary>Identifies a row by its stored cells. The writer's key was a function of these cells, so they are unique.</summary>
    /// <param name="Text">Stored form.</param>
    private sealed record StoredCells(string Text);
}
