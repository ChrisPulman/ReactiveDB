// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using NpgsqlTypes;

namespace ReactiveDB.UI.Data;

/// <summary>One open connection that runs SQL text with bound values. Operations run one after another.</summary>
internal sealed class ProviderConnection : IAsyncDisposable
{
    /// <summary>Seconds that a server has to answer before its connection counts as lost.</summary>
    private const int AnswerSeconds = 5;

    /// <summary>Characters that can stand before a parameter name.</summary>
    private const string Markers = "@:$";

    /// <summary>Severity of the notes that MySQL adds to ordinary statements.</summary>
    private const string Note = "Note";

    /// <summary>Provider connection.</summary>
    private readonly DbConnection _connection;

    /// <summary>Transaction that commands belong to, or null.</summary>
    private DbTransaction? _transaction;

    /// <summary>Initializes a new instance of the <see cref="ProviderConnection"/> class.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="connection">Closed connection.</param>
    private ProviderConnection(ProviderDialect dialect, DbConnection connection)
    {
        Dialect = dialect;
        _connection = connection;
        Listen();
    }

    /// <summary>Gets the adapter.</summary>
    internal ProviderDialect Dialect { get; }

    /// <summary>Gets the texts sent by the server.</summary>
    internal ProviderMessages Messages { get; } = new();

    /// <summary>Gets a value indicating whether the provider still considers the connection usable.</summary>
    internal bool IsOpen => _connection.State is not (ConnectionState.Closed or ConnectionState.Broken);

    /// <summary>Gets the server version text.</summary>
    internal string Version => _connection.ServerVersion;

    /// <summary>Gets the database in which the server searches names.</summary>
    internal string Database => _connection.Database;

    /// <summary>Gets a value indicating whether the server is MariaDB.</summary>
    internal bool IsMariaDb => _connection is MySqlConnection && Version.Contains("MariaDB", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets the process that serves this connection on a PostgreSQL server, or zero.</summary>
    internal int ProcessId => _connection is NpgsqlConnection server ? server.ProcessID : 0;

    /// <summary>Gets the work that follows when the connection has returned to its pool, or null.</summary>
    internal Func<ValueTask>? Returned { get; init; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_transaction is not null)
        {
            await _transaction.DisposeAsync().ConfigureAwait(false);
        }

        await _connection.DisposeAsync().ConfigureAwait(false);
        if (Returned is { } returned)
        {
            await returned().ConfigureAwait(false);
        }
    }

    /// <summary>Opens a connection.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="text">Connection string.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <param name="returned">Follows when the connection has returned to its pool, or null.</param>
    /// <returns>The open connection.</returns>
    internal static async ValueTask<ProviderConnection> OpenAsync(ProviderDialect dialect, string text, CancellationToken cancellationToken, Func<ValueTask>? returned = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = new ProviderConnection(dialect, dialect.Open(text)) { Returned = returned };
        try
        {
            await result._connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (Exception error)
        {
            await result.DisposeAsync().ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested && ProviderFault.Translate(error, cancellationToken) is { } replacement)
            {
                throw replacement;
            }

            throw;
        }
    }

    /// <summary>Closes the unused connections that a pool keeps for a source. A pooled SQLite connection keeps its file locked on Windows.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="text">Connection string of the pool.</param>
    /// <returns>Completion of the close.</returns>
    internal static async ValueTask ClearPoolAsync(ProviderDialect dialect, string text)
    {
        var connection = dialect.Open(text);
        await using var owned = connection.ConfigureAwait(false);
        switch (connection)
        {
            case SqliteConnection file:
            {
                SqliteConnection.ClearPool(file);
                break;
            }

            case NpgsqlConnection server:
            {
                NpgsqlConnection.ClearPool(server);
                break;
            }

            case MySqlConnection server:
            {
                await MySqlConnection.ClearPoolAsync(server).ConfigureAwait(false);
                break;
            }

            case SqlConnection server:
            {
                SqlConnection.ClearPool(server);
                break;
            }
        }
    }

    /// <summary>Creates a command.</summary>
    /// <param name="sql">Statement or script.</param>
    /// <param name="parameters">Values by name, or null.</param>
    /// <returns>The command, owned by the caller.</returns>
    internal DbCommand Command(string sql, IReadOnlyDictionary<string, object?>? parameters)
    {
        var command = _connection.CreateCommand();
        SqlCommandText.Set(command, sql);
        command.Transaction = _transaction;
        if (parameters is null)
        {
            return command;
        }

        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name.AsSpan().TrimStart(Markers).ToString();
            Bind(parameter, value);
            _ = command.Parameters.Add(parameter);
        }

        return command;
    }

    /// <summary>Assigns a value to a parameter.</summary>
    /// <param name="parameter">Destination.</param>
    /// <param name="value">CLR value, or null.</param>
    internal void Bind(DbParameter parameter, object? value)
    {
        if (parameter is SqlParameter { } time && value is DateTime)
        {
            // The inferred type is the older one, with a precision of 3 milliseconds.
            time.SqlDbType = SqlDbType.DateTime2;
            time.Value = value;
            return;
        }

        parameter.Value = value is null ? DBNull.Value : Dialect.Convert(value);
        if (parameter is not NpgsqlParameter server)
        {
            return;
        }

        server.Value = Limit(server.Value) ?? server.Value;

        // PostgreSQL never compares text with another type, but it reads text of unknown type as whatever the statement needs.
        if (server.Value is string or DBNull)
        {
            server.NpgsqlDbType = NpgsqlDbType.Unknown;
        }
    }

    /// <summary>Runs statements to their end and discards any rows.</summary>
    /// <param name="sql">Statement or script.</param>
    /// <param name="parameters">Values by name, or null.</param>
    /// <param name="cancellationToken">Stops the statements.</param>
    /// <returns>The number of changed rows.</returns>
    internal async ValueTask<long> ExecuteAsync(string sql, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken)
    {
        var reader = await ReadAsync(sql, parameters, null, cancellationToken).ConfigureAwait(false);
        await using var owned = reader.ConfigureAwait(false);
        while (await reader.NextResultAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        return reader.Affected;
    }

    /// <summary>Reads a number that describes the connection, which a working server answers at once.</summary>
    /// <param name="sql">Query for one number.</param>
    /// <param name="parameters">Values by name, or null.</param>
    /// <returns>The number, or zero when there is none.</returns>
    internal async ValueTask<long> ProbeAsync(string sql, IReadOnlyDictionary<string, object?>? parameters)
    {
        var command = Command(sql, parameters);
        await using var owned = command.ConfigureAwait(false);
        command.CommandTimeout = AnswerSeconds;
        return await command.ExecuteScalarAsync(CancellationToken.None).ConfigureAwait(false) is IConvertible and not DBNull and var value ? value.ToInt64(CultureInfo.InvariantCulture) : 0;
    }

    /// <summary>Starts statements and returns their results.</summary>
    /// <param name="sql">Statement or script.</param>
    /// <param name="parameters">Values by name, or null.</param>
    /// <param name="canStop">Decides whether unread rows can be left behind when the reader is disposed, or null to complete the statements.</param>
    /// <param name="cancellationToken">Stops the statements and every later read.</param>
    /// <returns>The reader, positioned before the first row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<ProviderReader> ReadAsync(string sql, IReadOnlyDictionary<string, object?>? parameters, Func<ValueTask<bool>>? canStop, CancellationToken cancellationToken) =>
        ProviderReader.OpenAsync(Command(sql, parameters), canStop, cancellationToken);

    /// <summary>Starts to send rows to a PostgreSQL server.</summary>
    /// <param name="sql">COPY statement in text form.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The writer, owned by the caller.</returns>
    /// <exception cref="NotSupportedException">The source is another server.</exception>
    internal async ValueTask<NpgsqlCopyTextWriter> CopyAsync(string sql, CancellationToken cancellationToken) => _connection is NpgsqlConnection server
        ? await server.BeginTextImportAsync(sql, cancellationToken).ConfigureAwait(false)
        : throw new NotSupportedException();

    /// <summary>Starts a transaction that later commands belong to.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Completion of the start.</returns>
    internal async ValueTask BeginAsync(CancellationToken cancellationToken)
    {
        try
        {
            _transaction = await _connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (ProviderFault.Translate(error, cancellationToken) is { } replacement)
        {
            throw replacement;
        }
    }

    /// <summary>Commits the transaction. This cannot be canceled, because its outcome would be unknown.</summary>
    /// <returns>Completion of the commit.</returns>
    internal async ValueTask CommitAsync()
    {
        if (_transaction is not { } transaction)
        {
            return;
        }

        await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
        await transaction.DisposeAsync().ConfigureAwait(false);
        _transaction = null;
    }

    /// <summary>Undoes the transaction. A failure is ignored, because closing the connection has the same effect.</summary>
    /// <returns>Completion of the attempt.</returns>
    internal async ValueTask RollbackAsync()
    {
        if (_transaction is not { } transaction)
        {
            return;
        }

        _transaction = null;
        try
        {
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception error) when (error is DbException or InvalidOperationException)
        {
            _ = error;
        }

        await transaction.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Asks the server for an answer, so that a connection lost while it was idle is noticed before a statement is sent.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Whether the connection still works.</returns>
    internal async ValueTask<bool> AnswersAsync(CancellationToken cancellationToken)
    {
        if (!IsOpen || _connection is SqliteConnection)
        {
            return IsOpen;
        }

        var before = (_connection as SqlConnection)?.ClientConnectionId;
        var command = Command("SELECT 1", null);
        await using var owned = command.ConfigureAwait(false);
        command.CommandTimeout = AnswerSeconds;
        try
        {
            _ = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

            // The SQL Server provider replaces a lost connection without a word, and temporary tables are gone.
            return before == (_connection as SqlConnection)?.ClientConnectionId;
        }
        catch (DbException)
        {
            // A failed PostgreSQL transaction refuses every statement, but the connection still works.
            return IsOpen;
        }
    }

    /// <summary>Reads whether a transaction is open, however it was started.</summary>
    /// <returns>Whether statements wait for a commit.</returns>
    internal ValueTask<bool> InTransactionAsync() => _connection switch
    {
        SqliteConnection file => new(SqliteNative.InTransaction(file)),
        NpgsqlConnection server => InPostgreSqlTransactionAsync(server),
        MySqlConnection when IsMariaDb => InCountedTransactionAsync("SELECT @@in_transaction"),
        MySqlConnection => InMySqlTransactionAsync(),
        _ => InCountedTransactionAsync("SELECT @@TRANCOUNT"),
    };

    /// <summary>Writes the first and last date of .NET as text, because the provider would send them as unlimited dates.</summary>
    /// <param name="value">Value for PostgreSQL.</param>
    /// <returns>Text such as 9999-12-31, or null for every other value.</returns>
    private static string? Limit(object? value) => value switch
    {
        DateOnly date when date == DateOnly.MinValue || date == DateOnly.MaxValue => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime time when time == DateTime.MinValue || time == DateTime.MaxValue => time.ToString("yyyy-MM-dd HH:mm:ss.FFFFFF", CultureInfo.InvariantCulture),
        DateTimeOffset time when time == DateTimeOffset.MinValue || time == DateTimeOffset.MaxValue => time.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFzzz", CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>Asks the PostgreSQL provider, which follows the state of the server.</summary>
    /// <param name="connection">Open connection.</param>
    /// <returns>Whether a transaction is open.</returns>
    private static async ValueTask<bool> InPostgreSqlTransactionAsync(NpgsqlConnection connection)
    {
        try
        {
            var probe = await connection.BeginTransactionAsync(CancellationToken.None).ConfigureAwait(false);
            await probe.DisposeAsync().ConfigureAwait(false);
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>Asks a MySQL server, which refuses to change the next transaction while one is open.</summary>
    /// <returns>Whether a transaction is open.</returns>
    private async ValueTask<bool> InMySqlTransactionAsync()
    {
        const int refused = 1568;
        var isReadOnly = await ProbeAsync("SELECT @@SESSION.transaction_read_only", null).ConfigureAwait(false) != 0;
        try
        {
            _ = await ProbeAsync(isReadOnly ? "SET TRANSACTION READ ONLY" : "SET TRANSACTION READ WRITE", null).ConfigureAwait(false);
            return false;
        }
        catch (MySqlException error) when (error.Number == refused)
        {
            return true;
        }
    }

    /// <summary>Asks a server that counts its open transactions.</summary>
    /// <param name="sql">Query for the number.</param>
    /// <returns>Whether a transaction is open.</returns>
    private async ValueTask<bool> InCountedTransactionAsync(string sql) => await ProbeAsync(sql, null).ConfigureAwait(false) != 0;

    /// <summary>Collects the texts that a server sends beside its results.</summary>
    private void Listen()
    {
        switch (_connection)
        {
            case NpgsqlConnection server:
            {
                server.Notice += (_, details) => Messages.Add($"{details.Notice.Severity}: {details.Notice.MessageText}");
                break;
            }

            case MySqlConnection server:
            {
                server.InfoMessage += (_, details) => AddWarnings(details.Errors);
                break;
            }

            case SqlConnection server:
            {
                server.InfoMessage += (_, details) => Messages.Add(details.Message);
                break;
            }
        }
    }

    /// <summary>Collects MySQL warnings.</summary>
    /// <param name="warnings">Warnings of the last statement.</param>
    private void AddWarnings(IReadOnlyList<MySqlError> warnings)
    {
        foreach (var warning in warnings)
        {
            Messages.Add(warning.Level == Note ? warning.Message : $"{warning.Level}: {warning.Message}");
        }
    }
}
