// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>One of two relations to compare, which can stream its rows in the order of <see cref="KeyValue"/>.</summary>
/// <param name="Label">Name of the relation in messages.</param>
/// <param name="Table">Definition of the relation. Its columns are the values of a row.</param>
/// <param name="Provider">Relational adapter, or null for ReactiveDB and files.</param>
/// <param name="Rows">Streams the rows ordered by key columns.</param>
internal sealed record CompareSide(
    string Label,
    TableModel Table,
    ProviderDialect? Provider,
    Func<IReadOnlyList<ColumnModel>, CancellationToken, IAsyncEnumerable<object?[]>> Rows)
{
    /// <summary>Creates a side for a relation of an open source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Definition.</param>
    /// <returns>The side.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static CompareSide For(IDataSession session, TableModel table) =>
        FromQuery($"{table.Item.Name} in {session.Name}", table, session.Dialect, (session as ProviderSession)?.Provider, session.ExecuteAsync);

    /// <summary>Creates a side for a relation of ReactiveDB.</summary>
    /// <param name="label">Name in messages.</param>
    /// <param name="table">Definition.</param>
    /// <param name="dialect">Writes names.</param>
    /// <param name="query">Runs a query on one state, for example <see cref="DatabaseSnapshot.QuerySql"/>.</param>
    /// <returns>The side.</returns>
    internal static CompareSide FromNamed(
        string label,
        TableModel table,
        ISqlDialect dialect,
        Func<string, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> query)
    {
        return new(label, table, null, ReadAsync);

        async IAsyncEnumerable<object?[]> ReadAsync(IReadOnlyList<ColumnModel> key, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var projector = new RowProjector(table.Columns);
            await foreach (var row in query(OrderedSql.Write(table, key, dialect, null), cancellationToken).ConfigureAwait(false))
            {
                yield return projector.FromNamed(row);
            }
        }
    }

    /// <summary>Creates a side for a relation of a relational source.</summary>
    /// <param name="label">Name in messages.</param>
    /// <param name="table">Definition.</param>
    /// <param name="database">Source.</param>
    /// <param name="provider">Relational adapter.</param>
    /// <param name="dialect">Writes names.</param>
    /// <param name="cell">Reads one value, or null to use the driver.</param>
    /// <returns>The side.</returns>
    internal static CompareSide FromServer(
        string label,
        TableModel table,
        RelationalDatabase database,
        ProviderDialect provider,
        ISqlDialect dialect,
        Func<IDataRecord, int, object?>? cell = null)
    {
        return new(label, table, provider, ReadAsync);

        async IAsyncEnumerable<object?[]> ReadAsync(IReadOnlyList<ColumnModel> key, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var sql = await OrderedSql.WriteAsync(table, key, dialect, provider, AnyAsync, cancellationToken).ConfigureAwait(false);
            await foreach (var row in database.QuerySqlAsync(sql, null, new RowProjector(table.Columns, cell).FromRecord, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }

        ValueTask<bool> AnyAsync(string sql, CancellationToken cancellationToken) =>
            database.QuerySqlAsync(sql, null, static record => record.FieldCount, cancellationToken).AnyAsync(cancellationToken);
    }

    /// <summary>Creates a side for any source that runs whole queries.</summary>
    /// <param name="label">Name in messages.</param>
    /// <param name="table">Definition.</param>
    /// <param name="dialect">Writes names.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB and files.</param>
    /// <param name="run">Runs a query.</param>
    /// <returns>The side.</returns>
    internal static CompareSide FromQuery(
        string label,
        TableModel table,
        ISqlDialect dialect,
        ProviderDialect? provider,
        Func<string, CancellationToken, ValueTask<ExecutionResult>> run)
    {
        return new(label, table, provider, ReadAsync);

        async IAsyncEnumerable<object?[]> ReadAsync(IReadOnlyList<ColumnModel> key, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var projector = new RowProjector(table.Columns);
            var sql = await OrderedSql.WriteAsync(table, key, dialect, provider, AnyAsync, cancellationToken).ConfigureAwait(false);
            var result = await run(sql, cancellationToken).ConfigureAwait(false);
            if (result.Rows is not { } rows)
            {
                yield break;
            }

            await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                yield return projector.FromPositional(rows.Columns.Current, row);
            }
        }

        async ValueTask<bool> AnyAsync(string sql, CancellationToken cancellationToken) =>
            (await run(sql, cancellationToken).ConfigureAwait(false)).Rows is { } rows && await rows.Rows.AnyAsync(cancellationToken).ConfigureAwait(false);
    }
}
