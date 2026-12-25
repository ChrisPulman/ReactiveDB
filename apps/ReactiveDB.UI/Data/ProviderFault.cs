// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;

namespace ReactiveDB.UI.Data;

/// <summary>Recognizes the different ways in which providers report a stopped statement.</summary>
internal static class ProviderFault
{
    /// <summary>Number of a SQL Server failure caused by the time limit.</summary>
    private const int SqlServerTimeout = -2;

    /// <summary>Replaces a failure that only says that the statement was stopped.</summary>
    /// <param name="error">Provider failure.</param>
    /// <param name="cancellationToken">Token of the operation.</param>
    /// <returns>The failure that callers expect, or null to keep the original one.</returns>
    internal static Exception? Translate(Exception error, CancellationToken cancellationToken)
    {
        if (error is OperationCanceledException)
        {
            return null;
        }

        if (cancellationToken.IsCancellationRequested || error is SqliteException { SqliteErrorCode: SqliteNative.Interrupted })
        {
            return new OperationCanceledException("The statement was stopped.", error, cancellationToken);
        }

        return IsTimeout(error)
            ? new TimeoutException("The statement was stopped because it reached the time limit of this connection. Allow more time in the connection settings, or make the statement smaller.", error)
            : null;
    }

    /// <summary>Reports whether a statement ran longer than its connection allows.</summary>
    /// <param name="error">Provider failure.</param>
    /// <returns>Whether the time limit caused it.</returns>
    private static bool IsTimeout(Exception error) => error is
        NpgsqlException { InnerException: TimeoutException } or MySqlException { ErrorCode: MySqlErrorCode.CommandTimeoutExpired } or SqlException { Number: SqlServerTimeout };
}
