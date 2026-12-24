// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Provides a live server fixture for the selected relational provider.</summary>
internal sealed partial class ServerFixture
{
    /// <summary>Streams rows using the selected provider's scan adapter.</summary>
    /// <param name="table">Literal table name.</param>
    /// <param name="options">Projection, filters, ordering and row bounds.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Detached result rows.</returns>
    /// <exception cref="InvalidOperationException">The provider is unknown.</exception>
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ScanAsync(string table, RelationalScan options, CancellationToken token) =>
        Provider switch
        {
            "sqlserver" => SqlServerLive.ScanAsync(Database, table, Schema, options, token),
            "postgresql" => PostgreSqlLive.ScanAsync(Database, table, Schema, options, token),
            "mysql" => MySqlLive.ScanAsync(Database, table, Schema, options, token),
            _ => throw new InvalidOperationException($"Unknown provider '{Provider}'."),
        };

    /// <summary>Streams projected rows using the selected provider's scan adapter.</summary>
    /// <typeparam name="T">Projected row type.</typeparam>
    /// <param name="table">Literal table name.</param>
    /// <param name="options">Projection, filters, ordering and row bounds.</param>
    /// <param name="project">Projects each provider record.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Projected rows.</returns>
    /// <exception cref="InvalidOperationException">The provider is unknown.</exception>
    internal IAsyncEnumerable<T> ScanAsync<T>(string table, RelationalScan options, Func<IDataRecord, T> project, CancellationToken token) =>
        Provider switch
        {
            "sqlserver" => SqlServerLive.ScanAsync(Database, table, Schema, options, project, token),
            "postgresql" => PostgreSqlLive.ScanAsync(Database, table, Schema, options, project, token),
            "mysql" => MySqlLive.ScanAsync(Database, table, Schema, options, project, token),
            _ => throw new InvalidOperationException($"Unknown provider '{Provider}'."),
        };
}
