// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks live catalog facades against recording provider connections.</summary>
public sealed class LiveCatalogTests
{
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
        results.Columns.Add("value", typeof(string));
        results.Rows.Add(value);
        var connection = new RecordingConnection { Results = results };
        var database = Connect(provider, () => connection);
        var rows = await Query(provider, database, "tables", table, schema).ToArrayAsync();
        await Assert.That(rows.Single()["value"]).IsEqualTo(value);
        var command = connection.Commands.Single();
        await Assert.That(command.Parameters.Cast<DbParameter>().Any(parameter => Equals(parameter.Value, schema))).IsTrue();
        await Assert.That(command.CommandText.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase)).IsTrue();

        connection = new RecordingConnection { Results = results };
        database = Connect(provider, () => connection);
        rows = await Query(provider, database, "columns", table, schema).ToArrayAsync();
        await Assert.That(rows.Single()["value"]).IsEqualTo(value);
        command = connection.Commands.Single();
        await Assert.That(command.Parameters.Cast<DbParameter>().Any(parameter => Equals(parameter.Value, table))).IsTrue();
        await Assert.That(command.Parameters.Cast<DbParameter>().Any(parameter => Equals(parameter.Value, schema))).IsTrue();
        await Assert.That(command.CommandText.Contains(table, StringComparison.Ordinal)).IsFalse();

        connection = new RecordingConnection { Results = results };
        database = Connect(provider, () => connection);
        rows = await Query(provider, database, "read", table, schema).ToArrayAsync();
        await Assert.That(rows.Single()["value"]).IsEqualTo(value);
        command = connection.Commands.Single();
        var expected = "SELECT * FROM " + Quote(provider, schema) + "." + Quote(provider, table);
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
        await Assert.That(() => Query(provider, null!, "tables", "items", "main")).Throws<ArgumentNullException>();
        await Assert.That(() => Query(provider, null!, "columns", "items", "main")).Throws<ArgumentNullException>();
        await Assert.That(() => Query(provider, null!, "read", "items", "main")).Throws<ArgumentNullException>();
        var database = Connect(provider, static () => new RecordingConnection());
        await Assert.That(() => Query(provider, database, "columns", string.Empty, "main")).Throws<ArgumentException>();
        await Assert.That(() => Query(provider, database, "read", string.Empty, "main")).Throws<ArgumentException>();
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
        string provider, RelationalDatabase database, string operation, string table, string schema) => (provider, operation) switch
    {
        ("sqlite", "tables") => SqliteLive.TablesAsync(database, schema),
        ("sqlite", "columns") => SqliteLive.ColumnsAsync(database, table, schema),
        ("sqlite", _) => SqliteLive.ReadTableAsync(database, table, schema),
        ("postgres", "tables") => PostgreSqlLive.TablesAsync(database, schema),
        ("postgres", "columns") => PostgreSqlLive.ColumnsAsync(database, table, schema),
        ("postgres", _) => PostgreSqlLive.ReadTableAsync(database, table, schema),
        ("mysql", "tables") => MySqlLive.TablesAsync(database, schema),
        ("mysql", "columns") => MySqlLive.ColumnsAsync(database, table, schema),
        ("mysql", _) => MySqlLive.ReadTableAsync(database, table, schema),
        (_, "tables") => SqlServerLive.TablesAsync(database, schema),
        (_, "columns") => SqlServerLive.ColumnsAsync(database, table, schema),
        _ => SqlServerLive.ReadTableAsync(database, table, schema),
    };

    /// <summary>Builds the expected delimited identifier for each dialect.</summary>
    /// <param name="provider">Provider identifier.</param>
    /// <param name="identifier">Literal identifier.</param>
    /// <returns>Delimited identifier.</returns>
    private static string Quote(string provider, string identifier) => provider switch
    {
        "mysql" => "`" + identifier.Replace("`", "``", StringComparison.Ordinal) + "`",
        "sqlserver" => "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]",
        _ => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"",
    };
}
