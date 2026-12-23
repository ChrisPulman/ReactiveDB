// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Creates isolated shared-memory SQLite fixtures for live-provider tests.</summary>
internal static class LiveRealFixture
{
    /// <summary>Opens an anchor connection that keeps a unique in-memory database alive.</summary>
    /// <returns>The open anchor connection.</returns>
    internal static async Task<SqliteConnection> OpenAsync()
    {
        var options = new SqliteConnectionStringBuilder
        {
            DataSource = $"reactivedb-{Guid.NewGuid():N}",
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
            Pooling = false,
            ForeignKeys = true,
        };
        var connection = new SqliteConnection(options.ToString());
        try
        {
            await connection.OpenAsync(CancellationToken.None);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Creates a live database whose connections use the anchor's shared database.</summary>
    /// <param name="anchor">Open connection retaining the in-memory database.</param>
    /// <returns>A live database using newly owned connections.</returns>
    internal static RelationalDatabase Database(SqliteConnection anchor)
    {
        var connectionString = anchor.ConnectionString;
        return SqliteLive.Connect(() => new SqliteConnection(connectionString));
    }

    /// <summary>Executes setup SQL on the anchor connection.</summary>
    /// <param name="anchor">Open fixture connection.</param>
    /// <param name="configure">Configures command text and parameters.</param>
    /// <returns>Execution completion.</returns>
    internal static async Task ExecuteAsync(SqliteConnection anchor, Action<SqliteCommand> configure)
    {
        await using var command = anchor.CreateCommand();
        configure(command);
        _ = await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}
