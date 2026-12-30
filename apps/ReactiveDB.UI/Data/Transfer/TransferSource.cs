// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Prepares tables, queries and shown rows for a transfer.</summary>
internal static class TransferSource
{
    /// <summary>Finds the relational adapter of a source, or null for ReactiveDB and files.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The adapter.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ProviderDialect? ProviderOf(IDataSession session) => (session as ProviderSession)?.Provider;

    /// <summary>Reports whether an offer has every row and column of a table, so the declared types of the table apply.</summary>
    /// <param name="offer">Rows.</param>
    /// <returns>Whether the query reads the table unchanged. Pages leave out the semicolon at its end.</returns>
    internal static bool IsWhole(RowsOffer offer) => offer.Relation is { } relation
        && offer.Sql.AsSpan().TrimEnd("; \r\n").SequenceEqual(offer.Session.SelectSql(relation).AsSpan().TrimEnd(';'));

    /// <summary>Prepares a table or view with its declared types. The types of a data file come from its first rows.</summary>
    /// <param name="session">Source.</param>
    /// <param name="relation">Table or view.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows, which must be read to release the source.</returns>
    internal static async Task<TransferRows> FromRelationAsync(IDataSession session, CatalogItem relation, CancellationToken cancellationToken)
    {
        if (session is FileSession or LinkSession)
        {
            var rows = await FromQueryAsync(session, relation.Name, session.SelectSql(relation), null, cancellationToken).ConfigureAwait(false);
            return rows with { Count = relation.Rows };
        }

        var table = await session.DescribeAsync(relation, cancellationToken).ConfigureAwait(false);
        var provider = ProviderOf(session);
        var columns = new TransferColumn[table.Columns.Count];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = new(table.Columns[index].Name, FormatOf(provider, table.Columns[index].Type));
        }

        return new(relation.Name, columns, token => ReadAsync(session, session.SelectSql(relation), null, new(), token))
        {
            Count = table.Rows,
            Table = table,
            Origin = session,
            Head = (count, token) => ReadAsync(session, session.Dialect.Select(new(table, [], []), 0, count), null, new(), token),
        };
    }

    /// <summary>Prepares a query, whose types come from its first rows.</summary>
    /// <param name="session">Source.</param>
    /// <param name="name">Name of the result.</param>
    /// <param name="sql">Query that changes nothing.</param>
    /// <param name="parameters">Parameters, or null.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows, which must be read to release the source.</returns>
    internal static Task<TransferRows> FromQueryAsync(
        IDataSession session,
        string name,
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken cancellationToken)
    {
        var names = new ColumnNames();
        return FromAsync(name, names, token => ReadAsync(session, sql, parameters, names, token), cancellationToken);
    }

    /// <summary>Prepares rows that the application already received.</summary>
    /// <param name="name">Name of the result.</param>
    /// <param name="rows">Received rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    internal static async Task<TransferRows> FromReceivedAsync(string name, IRowSource rows, CancellationToken cancellationToken)
    {
        var count = rows.Count;
        var result = await FromAsync(name, rows.Columns, token => rows.ScanAsync(0, count, token), cancellationToken).ConfigureAwait(false);
        return result with { Count = count };
    }

    /// <summary>Prepares the received rows of an offer. Those of a whole table have the declared types and keys of the table.</summary>
    /// <param name="offer">Rows of a page.</param>
    /// <param name="rows">Received rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    internal static async Task<TransferRows> FromReceivedAsync(RowsOffer offer, IRowSource rows, CancellationToken cancellationToken)
    {
        var received = await FromReceivedAsync(offer.Name, rows, cancellationToken).ConfigureAwait(false);
        if (!IsWhole(offer) || offer.Session is FileSession or LinkSession)
        {
            return received;
        }

        try
        {
            var table = await FromRelationAsync(offer.Session, offer.Relation!, cancellationToken).ConfigureAwait(false);
            return table.Names.AsSpan().SequenceEqual(received.Names) ? table with { Name = offer.Name, Count = received.Count, Open = received.Open, Head = null } : received;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // The rows are here already, so a lost connection or a removed table must not stop the transfer.
            return received;
        }
    }

    /// <summary>Prepares a stream that can be read only once.</summary>
    /// <param name="name">Name of the result.</param>
    /// <param name="rows">Stream.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    internal static async Task<TransferRows> FromStreamAsync(string name, ResultSet rows, CancellationToken cancellationToken)
    {
        var result = await FromAsync(name, rows.Columns, _ => rows.Rows, cancellationToken).ConfigureAwait(false);
        return result with { CanRestart = false };
    }

    /// <summary>Reads the first rows to find the types, then continues with the same stream.</summary>
    /// <param name="name">Name of the result.</param>
    /// <param name="names">Column names, which can grow while rows are read.</param>
    /// <param name="open">Starts reading from the first row.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    internal static async Task<TransferRows> FromAsync(
        string name,
        ColumnNames names,
        Func<CancellationToken, IAsyncEnumerable<object?[]>> open,
        CancellationToken cancellationToken)
    {
        var sampled = await SampledRows.ReadAsync(open, cancellationToken).ConfigureAwait(false);
        var columns = new TransferColumn[names.Current.Length];
        var unique = UniqueNames.For(names.Current);
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = new(unique[index], sampled.Format(index));
        }

        return new(name, columns, sampled.Open) { Found = names };
    }

    /// <summary>Runs a query and passes its rows on.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="parameters">Parameters, or null.</param>
    /// <param name="names">Receives the column names.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    /// <exception cref="InvalidOperationException">The statement returns no rows.</exception>
    internal static async IAsyncEnumerable<object?[]> ReadAsync(
        IDataSession session,
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        ColumnNames names,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = LinkSession.OpenQueries(session);
        await using var closing = channel.ConfigureAwait(false);
        await foreach (var statement in channel.ExecuteAsync(sql, new(0, parameters), cancellationToken).ConfigureAwait(false))
        {
            if (statement.Rows is not { } result)
            {
                continue;
            }

            names.Set(result.Columns.Current);
            await foreach (var row in result.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                if (names.Current.Length != result.Columns.Current.Length)
                {
                    names.Set(result.Columns.Current);
                }

                yield return row;
            }

            names.Set(result.Columns.Current);
            yield break;
        }

        throw new InvalidOperationException("The statement returns no rows.");
    }

    /// <summary>Finds the rules of a column. SQLite stores exact numbers as approximate ones, but its declared decimals tell what is meant.</summary>
    /// <param name="provider">Adapter of the source, or null for ReactiveDB.</param>
    /// <param name="type">Declared type.</param>
    /// <returns>Rules.</returns>
    private static ColumnFormat FormatOf(ProviderDialect? provider, string type)
    {
        var format = ColumnFormats.For(provider, type);
        if (provider != ProviderDialect.Sqlite || format.Kind is not ValueKind.Number)
        {
            return format;
        }

        var declared = DeclaredType.Parse(type);
        return declared.Number(0) is > 0 and <= StoredFormats.MaximumPrecision and var precision
            ? new(ValueKind.Number, typeof(decimal)) { Precision = precision, Scale = Math.Clamp(declared.Number(1), 0, precision) }
            : format;
    }
}
