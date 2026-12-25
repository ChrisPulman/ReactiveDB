// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.UI.Data;

/// <summary>Decides whether a running query may be stopped at the row limit. On PostgreSQL it also keeps an open transaction usable when the query fails or is stopped.</summary>
internal sealed class ProviderGuard : IAsyncDisposable
{
    /// <summary>Counts the transactions and savepoints that have written something, because each of them holds a lock on its own number.</summary>
    private const string Writes = "SELECT count(*) FROM pg_locks WHERE locktype = 'transactionid' AND mode = 'ExclusiveLock' AND pid = @process";

    /// <summary>Connection that runs the query.</summary>
    private readonly ProviderConnection _connection;

    /// <summary>Settings of a second connection, which can look at the first while it is busy.</summary>
    private readonly string _text;

    /// <summary>Whether a savepoint protects the transaction.</summary>
    private readonly bool _hasSavepoint;

    /// <summary>Written transactions and savepoints before the query.</summary>
    private readonly long _writes;

    /// <summary>Whether the query reached its end.</summary>
    private bool _isKept;

    /// <summary>Initializes a new instance of the <see cref="ProviderGuard"/> class.</summary>
    /// <param name="connection">Connection that runs the query.</param>
    /// <param name="text">Settings of a second connection.</param>
    /// <param name="hasSavepoint">Whether a savepoint protects the transaction.</param>
    /// <param name="writes">Written transactions and savepoints before the query.</param>
    private ProviderGuard(ProviderConnection connection, string text, bool hasSavepoint, long writes)
    {
        _connection = connection;
        _text = text;
        _hasSavepoint = hasSavepoint;
        _writes = writes;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (!_hasSavepoint || !_connection.IsOpen)
        {
            return;
        }

        const string release = "RELEASE SAVEPOINT reactivedb_query";
        try
        {
            _ = await _connection.ProbeAsync(_isKept ? release : $"ROLLBACK TO SAVEPOINT reactivedb_query; {release}", null).ConfigureAwait(false);
        }
        catch (DbException error)
        {
            // The connection was lost, and the failure of the query says so.
            _ = error;
        }
    }

    /// <summary>Prepares a query.</summary>
    /// <param name="connection">Connection that runs the query.</param>
    /// <param name="text">Settings of a second connection.</param>
    /// <param name="hasTransaction">Whether the query runs inside an open transaction.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The guard, which ends the protection when it is disposed.</returns>
    internal static async ValueTask<ProviderGuard> StartAsync(ProviderConnection connection, string text, bool hasTransaction, CancellationToken cancellationToken)
    {
        if (!hasTransaction || connection.Dialect != ProviderDialect.PostgreSql)
        {
            return new(connection, text, false, 0);
        }

        var writes = await connection.ProbeAsync(Writes, Process(connection)).ConfigureAwait(false);
        _ = await connection.ExecuteAsync("SAVEPOINT reactivedb_query", null, cancellationToken).ConfigureAwait(false);
        return new(connection, text, true, writes);
    }

    /// <summary>Notes how the query ended.</summary>
    /// <param name="isKept">Whether it reached its end, so that its effects are kept.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void End(bool isKept) => _isKept = isKept;

    /// <summary>Checks whether stopping the query loses nothing. A function called by a query can write.</summary>
    /// <returns>Whether the query can be stopped.</returns>
    internal async ValueTask<bool> CanStopAsync()
    {
        if (_connection.Dialect != ProviderDialect.PostgreSql)
        {
            return true;
        }

        try
        {
            var other = await ProviderConnection.OpenAsync(_connection.Dialect, _text, CancellationToken.None).ConfigureAwait(false);
            await using var owned = other.ConfigureAwait(false);
            return await other.ProbeAsync(Writes, Process(_connection)).ConfigureAwait(false) == _writes;
        }
        catch (DbException)
        {
            return false;
        }
    }

    /// <summary>Creates the parameter that names a server process.</summary>
    /// <param name="connection">Connection served by the process.</param>
    /// <returns>The parameter.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Process(ProviderConnection connection) => new(StringComparer.Ordinal) { ["process"] = connection.ProcessId };
}
