// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks live scan option snapshots and deferred per-enumeration provider ownership.</summary>
public sealed class LiveScanSnapshotTests
{
    /// <summary>The physical table name.</summary>
    private const string TableName = "items";

    /// <summary>The physical schema name.</summary>
    private const string SchemaName = "main";

    /// <summary>The requested physical column.</summary>
    private const string Id = "id";

    /// <summary>The replacement identifier that must never enter captured SQL.</summary>
    private const string Changed = "changed";

    /// <summary>The expected number of independently opened connections.</summary>
    private const int Two = 2;

    /// <summary>Mutable option lists are copied before a lazy query is returned.</summary>
    /// <param name="dialect">Public provider adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sqlite")]
    [Arguments("postgres")]
    [Arguments("mysql")]
    [Arguments("sqlserver")]
    public async Task MutableListsAreSnapshotted(string dialect)
    {
        var connections = new List<RecordingConnection>();
        var database = new RelationalDatabase(() =>
        {
            var connection = CreateConnection();
            connections.Add(connection);
            return connection;
        });
        List<string> columns = [Id];
        List<RelationalFilter> filters = [new(Id, RelationalComparison.Equal, 1)];
        List<RelationalOrder> order = [new(Id, false)];
        var options = new RelationalScan { Columns = columns, Filters = filters, OrderBy = order };
        var query = Scan(dialect, database, options);
        columns[0] = Changed;
        filters[0] = new(Changed, RelationalComparison.NotEqual, 1);
        order[0] = new(Changed, true);
        await Assert.That(connections.Count).IsEqualTo(0);
        _ = await query.ToArrayAsync();
        _ = await query.ToArrayAsync();
        await Assert.That(connections.Count).IsEqualTo(Two);
        var first = connections[0].Commands[0].CommandText;
        await Assert.That(first.Contains(Changed, StringComparison.Ordinal)).IsFalse();
        await Assert.That(first.Contains("ASC", StringComparison.Ordinal)).IsTrue();
        await Assert.That(connections[1].Commands[0].CommandText).IsEqualTo(first);
        await Assert.That(connections[0]).IsNotSameReferenceAs(connections[1]);
        foreach (var connection in connections)
        {
            await Assert.That(connection.Disposed).IsTrue();
        }
    }

    /// <summary>Default scans select all columns and defer the factory until enumeration starts.</summary>
    /// <param name="dialect">Public provider adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sqlite")]
    [Arguments("postgres")]
    [Arguments("mysql")]
    [Arguments("sqlserver")]
    public async Task DefaultScanIsLazyAndRepeatable(string dialect)
    {
        var connections = new List<RecordingConnection>();
        var database = new RelationalDatabase(() =>
        {
            var connection = CreateConnection();
            connections.Add(connection);
            return connection;
        });
        var query = Scan(dialect, database, new());
        await Assert.That(connections.Count).IsEqualTo(0);
        await using (var cursor = query.GetAsyncEnumerator())
        {
            await Assert.That(connections.Count).IsEqualTo(0);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[Id]).IsEqualTo(1);
            await Assert.That(cursor.Current["name"]).IsEqualTo("first");
        }

        _ = await query.ToArrayAsync();
        await Assert.That(connections.Count).IsEqualTo(Two);
        foreach (var connection in connections)
        {
            await Assert.That(connection.Commands[0].CommandText.StartsWith("SELECT * FROM", StringComparison.OrdinalIgnoreCase)).IsTrue();
            await Assert.That(connection.Disposed).IsTrue();
        }
    }

    /// <summary>Calls one public scan adapter with a common physical relation.</summary>
    /// <param name="dialect">Adapter name.</param>
    /// <param name="database">Provider factory owner.</param>
    /// <param name="options">Captured scan options.</param>
    /// <returns>The deferred query.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Scan(string dialect, RelationalDatabase database, RelationalScan options) => dialect switch
    {
        "sqlite" => SqliteLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
        "postgres" => PostgreSqlLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
        "mysql" => MySqlLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
        _ => SqlServerLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
    };

    /// <summary>Creates independent provider results for each connection lifetime.</summary>
    /// <returns>The recording connection.</returns>
    private static RecordingConnection CreateConnection()
    {
        var table = new DataTable();
        _ = table.Columns.Add(Id, typeof(int));
        _ = table.Columns.Add("name", typeof(string));
        _ = table.Rows.Add(1, "first");
        return new RecordingConnection { Results = table };
    }
}
