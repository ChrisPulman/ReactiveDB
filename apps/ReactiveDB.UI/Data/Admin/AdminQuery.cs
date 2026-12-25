// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>A fixed query that fills an administration list.</summary>
/// <param name="Sql">Query in the dialect of the source, most important rows first.</param>
/// <param name="Columns">Titles and formats of the returned columns.</param>
internal sealed record AdminQuery(string Sql, params AdminColumn[] Columns)
{
    /// <summary>Gets a query that returns a row when the source can answer, or null when it always can.</summary>
    internal string? Condition { get; init; }

    /// <summary>Gets the explanation shown when the source cannot answer.</summary>
    internal string Requirement { get; init; } = string.Empty;

    /// <summary>Reads the list from a relational source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The list.</returns>
    /// <exception cref="NotSupportedException">The source does not collect these facts.</exception>
    internal async Task<AdminTable> ReadAsync(ProviderSession session, CancellationToken cancellationToken)
    {
        if (Condition is not null && !await AnyAsync(session, Condition, cancellationToken).ConfigureAwait(false))
        {
            throw new NotSupportedException(Requirement);
        }

        var sql = session.Provider == ProviderDialect.SqlServer ? SqlServerCatalog.WithoutWaiting(Sql, false) : Sql;
        return await AdminTable.ReadAsync(Columns, session.RowsAsync(sql, null, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the list from one state of a ReactiveDB database.</summary>
    /// <param name="snapshot">State.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<AdminTable> ReadAsync(DatabaseSnapshot snapshot, CancellationToken cancellationToken) =>
        AdminTable.ReadAsync(Columns, ResultSet.FromNamed(snapshot.QuerySql(Sql, cancellationToken), cancellationToken).Rows, cancellationToken);

    /// <summary>Reports whether a query returns a row.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Whether it does.</returns>
    private static async Task<bool> AnyAsync(ProviderSession session, string sql, CancellationToken cancellationToken)
    {
        await using var rows = session.RowsAsync(sql, null, cancellationToken).GetAsyncEnumerator(cancellationToken);
        return await rows.MoveNextAsync().ConfigureAwait(false);
    }
}
