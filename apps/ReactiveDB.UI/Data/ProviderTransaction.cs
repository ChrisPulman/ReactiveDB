// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Runs statements that take effect together. Finish reading one query before starting the next operation.</summary>
/// <param name="connection">Connection with an open transaction.</param>
internal sealed class ProviderTransaction(ProviderConnection connection)
{
    /// <summary>Runs a statement and discards any rows.</summary>
    /// <param name="sql">Statement or script.</param>
    /// <param name="parameters">Values by name, or null.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>The number of rows that matched, even when a value stayed the same.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> ExecuteAsync(string sql, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken) =>
        connection.ExecuteAsync(sql, parameters, cancellationToken);

    /// <summary>Reads named rows.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="parameters">Values by name, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Values by column name without regard to case.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(string sql, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken) =>
        ProviderRows.ReadNamedAsync(connection, sql, parameters, cancellationToken);

    /// <summary>Reads positional rows.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="parameters">Values by name, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Values in column order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IAsyncEnumerable<object?[]> RowsAsync(string sql, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken) =>
        ProviderRows.ReadAsync(connection, sql, parameters, cancellationToken);
}
