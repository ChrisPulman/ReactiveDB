// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace ReactiveDB.UI.Data;

/// <summary>SQLite functions that its ADO.NET provider does not offer.</summary>
internal static class SqliteNative
{
    /// <summary>Result code of an interrupted statement.</summary>
    internal const int Interrupted = 9;

    /// <summary>Initializes static members of the <see cref="SqliteNative"/> class. A script can be split before the first connection loads the library.</summary>
    static SqliteNative() => Batteries_V2.Init();

    /// <summary>Stops the running statement of a connection. It can be called from any thread, and does nothing when no statement runs.</summary>
    /// <param name="connection">Open connection.</param>
    internal static void Interrupt(SqliteConnection connection)
    {
        if (connection.Handle is { IsInvalid: false, IsClosed: false } handle)
        {
            raw.sqlite3_interrupt(handle);
        }
    }

    /// <summary>Reports whether a transaction is open, however it was started.</summary>
    /// <param name="connection">Open connection.</param>
    /// <returns>Whether statements wait for a commit.</returns>
    internal static bool InTransaction(SqliteConnection connection) => connection.Handle is { } handle && raw.sqlite3_get_autocommit(handle) == 0;

    /// <summary>Reports whether text ending in a semicolon is a whole statement, so that trigger bodies stay together.</summary>
    /// <param name="sql">Candidate statement.</param>
    /// <returns>Whether SQLite needs no further text.</returns>
    internal static bool IsComplete(string sql) => raw.sqlite3_complete(sql) != 0;
}
