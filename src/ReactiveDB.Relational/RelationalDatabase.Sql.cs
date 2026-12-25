// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB;

/// <summary>Runs SQL supplied as text, for hosts such as query editors whose purpose is to accept commands from their user.</summary>
public sealed partial class RelationalDatabase
{
    /// <summary>Executes SQL text on a fresh connection.</summary>
    /// <param name="sql">Complete command text. It runs with every permission of the connection, so never build it from untrusted values.</param>
    /// <param name="parameters">Optional parameter names and typed values.</param>
    /// <param name="cancellationToken">Cancels connection opening or command execution.</param>
    /// <returns>The affected row count reported by the provider.</returns>
    public async Task<int> ExecuteSqlAsync(string sql, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        cancellationToken.ThrowIfCancellationRequested();
        await using var source = new CatalogSource(CreateConnection);
        await using var command = source.CreateCommand(sql);
        RelationalSession.AddParameters(command, parameters);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Streams projected results of SQL text while retaining the owned connection until enumeration ends.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="sql">Complete query text. It runs with every permission of the connection, so never build it from untrusted values.</param>
    /// <param name="parameters">Optional parameter names and typed values.</param>
    /// <param name="project">Projects the current record before the reader advances.</param>
    /// <param name="cancellationToken">Cancels connection opening, execution, or enumeration.</param>
    /// <returns>Projected query results.</returns>
    public IAsyncEnumerable<T> QuerySqlAsync<T>(
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        Func<IDataRecord, T> project,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(project);
        return ReadCatalogAsync(sql, parameters, project, cancellationToken);
    }
}
