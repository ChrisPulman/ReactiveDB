// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks live catalog facades against recording provider connections.</summary>
public sealed class LiveCatalogTests
{
    /// <summary>Fixture output column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Column discovery operation.</summary>
    private const string ColumnsOperation = "columns";

    /// <summary>Fixture table name.</summary>
    private const string ItemsTable = "items";

    /// <summary>Checks catalog parameters, row streaming and identifier escaping.</summary>
    /// <param name="provider">Provider identifier.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("sqlite")]
    [Arguments("postgres")]
    [Arguments("mysql")]
    [Arguments("sqlserver")]
    public async Task CatalogAndRead(string provider)
    {
        const string schema = "odd\"`]schema";
        const string table = "odd\"`].table";
        const string value = "recorded";
        var results = new DataTable();
        _ = results.Columns.Add(ValueColumn, typeof(string));
        _ = results.Rows.Add(value);
        var connection = new RecordingConnection { Results = results };
        var database = Connect(provider, () => connection);
        var rows = await Query(provider, database, "tables", table, schema).ToArrayAsync();
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(value);
        var command = connection.Commands[0];
        await Assert.That(HasValue(command, schema)).IsTrue();
        await Assert.That(command.CommandText.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase)).IsTrue();

        connection = new() { Results = results };
        database = Connect(provider, () => connection);
        rows = await Query(provider, database, ColumnsOperation, table, schema).ToArrayAsync();
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(value);
        command = connection.Commands[0];
        await Assert.That(HasValue(command, table)).IsTrue();
        await Assert.That(HasValue(command, schema)).IsTrue();
        await Assert.That(command.CommandText.Contains(table, StringComparison.Ordinal)).IsFalse();

        connection = new() { Results = results };
        database = Connect(provider, () => connection);
        rows = await Query(provider, database, "read", table, schema).ToArrayAsync();
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(value);
        command = connection.Commands[0];
        var expected = $"SELECT * FROM {Quote(provider, schema)}.{Quote(provider, table)}";
        await Assert.That(command.CommandText).IsEqualTo(expected);
        await Assert.That(command.Parameters.Count).IsEqualTo(0);
    }

    /// <summary>Rejects invalid facade arguments before executing commands.</summary>
    /// <param name="provider">Provider identifier.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("sqlite")]
    [Arguments("postgres")]
    [Arguments("mysql")]
    [Arguments("sqlserver")]
    public async Task Guards(string provider)
    {
        await Assert.That(() => Connect(provider, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => Query(provider, null!, "tables", ItemsTable, "main")).Throws<ArgumentNullException>();
        await Assert.That(() => Query(provider, null!, ColumnsOperation, ItemsTable, "main")).Throws<ArgumentNullException>();
        await Assert.That(() => Query(provider, null!, "read", ItemsTable, "main")).Throws<ArgumentNullException>();
        var database = Connect(provider, static () => new RecordingConnection());
        await Assert.That(() => Query(provider, database, ColumnsOperation, string.Empty, "main")).Throws<ArgumentException>();
        await Assert.That(() => Query(provider, database, "read", string.Empty, "main")).Throws<ArgumentException>();
        await Assert.That(() => Query(provider, database, ColumnsOperation, null!, "main")).Throws<ArgumentNullException>();
        await Assert.That(() => Query(provider, database, "read", null!, "main")).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects embedded null characters in dialects that validate identifier terminators.</summary>
    /// <param name="provider">Provider identifier.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("sqlite")]
    [Arguments("mysql")]
    [Arguments("postgres")]
    [Arguments("sqlserver")]
    public async Task RejectsIdentifierTerminators(string provider)
    {
        var database = Connect(provider, static () => new RecordingConnection());
        const string invalid = "bad\0identifier";
        await Assert.That(() => Query(provider, database, "read", invalid, "main")).Throws<ArgumentException>();
        await Assert.That(() => Query(provider, database, "read", ItemsTable, invalid)).Throws<ArgumentException>();
    }

    /// <summary>Passes a SQL null schema parameter when MySQL should use the current database.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MySqlCurrentDatabase()
    {
        var connection = new RecordingConnection();
        var database = MySqlLive.Connect(() => connection);
        _ = await MySqlLive.TablesAsync(database, null, CancellationToken.None).ToArrayAsync();
        var command = connection.Commands[0];
        await Assert.That(command.CommandText.Contains("COALESCE(@schema, DATABASE())", StringComparison.Ordinal)).IsTrue();
        await Assert.That(command.Parameters[0].Value).IsEqualTo(DBNull.Value);

        connection = new();
        database = MySqlLive.Connect(() => connection);
        _ = await MySqlLive.ReadTableAsync(database, "t`name", null, CancellationToken.None).ToArrayAsync();
        await Assert.That(connection.Commands[0].CommandText).IsEqualTo("SELECT * FROM `t``name`");
    }

    /// <summary>Constructs the selected live facade.</summary>
    /// <param name="provider">Provider identifier.</param>
    /// <param name="factory">Connection factory.</param>
    /// <returns>The facade.</returns>
    private static RelationalDatabase Connect(string provider, Func<DbConnection> factory) => provider switch
    {
        "sqlite" => SqliteLive.Connect(factory),
        "postgres" => PostgreSqlLive.Connect(factory),
        "mysql" => MySqlLive.Connect(factory),
        _ => SqlServerLive.Connect(factory),
    };

    /// <summary>Dispatches the requested facade operation.</summary>
    /// <param name="provider">Provider identifier.</param>
    /// <param name="database">Live facade.</param>
    /// <param name="operation">Catalog operation.</param>
    /// <param name="table">Table identifier.</param>
    /// <param name="schema">Schema identifier.</param>
    /// <returns>Provider rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(
        string provider,
        RelationalDatabase database,
        string operation,
        string table,
        string schema) => (provider, operation) switch
    {
        ("sqlite", "tables") => SqliteLive.TablesAsync(database, schema, CancellationToken.None),
        ("sqlite", ColumnsOperation) => SqliteLive.ColumnsAsync(database, table, schema, CancellationToken.None),
        ("sqlite", _) => SqliteLive.ReadTableAsync(database, table, schema, CancellationToken.None),
        ("postgres", "tables") => PostgreSqlLive.TablesAsync(database, schema, CancellationToken.None),
        ("postgres", ColumnsOperation) => PostgreSqlLive.ColumnsAsync(database, table, schema, CancellationToken.None),
        ("postgres", _) => PostgreSqlLive.ReadTableAsync(database, table, schema, CancellationToken.None),
        ("mysql", "tables") => MySqlLive.TablesAsync(database, schema, CancellationToken.None),
        ("mysql", ColumnsOperation) => MySqlLive.ColumnsAsync(database, table, schema, CancellationToken.None),
        ("mysql", _) => MySqlLive.ReadTableAsync(database, table, schema, CancellationToken.None),
        (_, "tables") => SqlServerLive.TablesAsync(database, schema, CancellationToken.None),
        (_, ColumnsOperation) => SqlServerLive.ColumnsAsync(database, table, schema, CancellationToken.None),
        _ => SqlServerLive.ReadTableAsync(database, table, schema, CancellationToken.None),
    };

    /// <summary>Builds the expected delimited identifier for each dialect.</summary>
    /// <param name="provider">Provider identifier.</param>
    /// <param name="identifier">Literal identifier.</param>
    /// <returns>Delimited identifier.</returns>
    private static string Quote(string provider, string identifier) => provider switch
    {
        "mysql" => $"`{identifier.Replace("`", "``", StringComparison.Ordinal)}`",
        "sqlserver" => $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]",
        _ => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"",
    };

    /// <summary>Checks the bound provider values.</summary>
    /// <param name="command">Recorded command.</param>
    /// <param name="value">Expected parameter value.</param>
    /// <returns>Whether the value was bound.</returns>
    private static bool HasValue(DbCommand command, string value)
    {
        foreach (DbParameter parameter in command.Parameters)
        {
            if (Equals(parameter.Value, value))
            {
                return true;
            }
        }

        return false;
    }
}
