// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Dispatches live catalog and table queries to the selected provider.</summary>
internal sealed partial class ServerFixture
{
    /// <summary>Message for an unsupported dialect.</summary>
    private const string UnknownProviderMessage = "Unknown server provider.";

    /// <summary>Lists tables in the fixture schema.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Provider catalog rows.</returns>
    /// <exception cref="InvalidOperationException">The selected provider is unknown.</exception>
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> TablesAsync(CancellationToken token) => Provider switch
    {
        "sqlserver" => SqlServerLive.TablesAsync(Database, Schema, token),
        "postgresql" => PostgreSqlLive.TablesAsync(Database, Schema, token),
        "mysql" => MySqlLive.TablesAsync(Database, Schema, token),
        _ => throw new InvalidOperationException(UnknownProviderMessage),
    };

    /// <summary>Lists the columns of a table in the fixture schema.</summary>
    /// <param name="table">Literal table name.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Provider column metadata.</returns>
    /// <exception cref="InvalidOperationException">The selected provider is unknown.</exception>
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ColumnsAsync(string table, CancellationToken token) => Provider switch
    {
        "sqlserver" => SqlServerLive.ColumnsAsync(Database, table, Schema, token),
        "postgresql" => PostgreSqlLive.ColumnsAsync(Database, table, Schema, token),
        "mysql" => MySqlLive.ColumnsAsync(Database, table, Schema, token),
        _ => throw new InvalidOperationException(UnknownProviderMessage),
    };

    /// <summary>Reads all rows of a table in the fixture schema.</summary>
    /// <param name="table">Literal table name.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Provider table rows.</returns>
    /// <exception cref="InvalidOperationException">The selected provider is unknown.</exception>
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(string table, CancellationToken token) => Provider switch
    {
        "sqlserver" => SqlServerLive.ReadTableAsync(Database, table, Schema, token),
        "postgresql" => PostgreSqlLive.ReadTableAsync(Database, table, Schema, token),
        "mysql" => MySqlLive.ReadTableAsync(Database, table, Schema, token),
        _ => throw new InvalidOperationException(UnknownProviderMessage),
    };
}
