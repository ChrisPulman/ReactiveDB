// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite attached-schema qualification on each provider connection.</summary>
public sealed class LiveRealAttachedSchemaTests
{
    /// <summary>Attached schema containing both a dot and a quote.</summary>
    private const string SchemaName = "aux.\"quoted";

    /// <summary>Value in the attached table, distinct from the main table.</summary>
    private const long AttachedId = 7;

    /// <summary>Column declared only by the attached table.</summary>
    private const string IdColumn = "id";

    /// <summary>Scans, projected reads and column metadata use the requested attached schema.</summary>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    public async Task AttachedSchemaIsQualifiedPerConnection()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = """
            CREATE TABLE main.items (wrong_column INTEGER);
            INSERT INTO main.items VALUES (99);
            CREATE VIEW main.item_view AS SELECT wrong_column FROM items;
            """);
        var connectionString = anchor.ConnectionString;
        var database = SqliteLive.Connect(() => Connection(connectionString));
        var options = new RelationalScan { Columns = [IdColumn], Filters = [new(IdColumn, RelationalComparison.Equal, AttachedId)], OrderBy = [new(IdColumn, false)] };
        var scan = await SqliteLive.ScanAsync(database, "items", SchemaName, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(scan.Length).IsEqualTo(1);
        await Assert.That(scan[0][IdColumn]).IsEqualTo((object)AttachedId);
        var projected = await SqliteLive.ReadTableAsync(database, "item_view", SchemaName, static record => record.GetInt64(0), CancellationToken.None).ToArrayAsync();
        await Assert.That(projected.Length).IsEqualTo(1);
        await Assert.That(projected[0]).IsEqualTo(AttachedId);
        var columns = await SqliteLive.ColumnsAsync(database, "items", SchemaName, CancellationToken.None).ToArrayAsync();
        await Assert.That(columns.Length).IsEqualTo(1);
        await Assert.That(columns[0]["name"]).IsEqualTo(IdColumn);
    }

    /// <summary>Creates a closed connection that attaches its own in-memory schema on open.</summary>
    /// <param name="connectionString">Shared main-database connection settings.</param>
    /// <returns>New closed provider connection.</returns>
    private static SqliteConnection Connection(string connectionString)
    {
        var connection = new SqliteConnection(connectionString);
        connection.StateChange += static (sender, args) =>
        {
            if (args.CurrentState == ConnectionState.Open)
            {
                Initialize((SqliteConnection)sender!);
            }
        };
        return connection;
    }

    /// <summary>Creates attached objects without opening a disk database.</summary>
    /// <param name="connection">Just-opened provider connection.</param>
    private static void Initialize(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            ATTACH DATABASE ':memory:' AS "aux.""quoted";
            CREATE TABLE "aux.""quoted".items (id INTEGER);
            INSERT INTO "aux.""quoted".items VALUES (7);
            CREATE VIEW "aux.""quoted".item_view AS SELECT id FROM items;
            """;
        _ = command.ExecuteNonQuery();
    }
}
