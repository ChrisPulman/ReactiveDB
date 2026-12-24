// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks storage metadata isolation between SQLite schemas.</summary>
public sealed class LiveRealStorageAttachedTests
{
    /// <summary>Attached schema with a dot and quote in its literal name.</summary>
    private const string AttachedSchema = "aux.\"quoted";

    /// <summary>Schema-version metadata key.</summary>
    private const string SchemaVersion = "schema_version";

    /// <summary>User-version metadata key.</summary>
    private const string UserVersion = "user_version";

    /// <summary>Application identifier metadata key.</summary>
    private const string ApplicationId = "application_id";

    /// <summary>Main schema version.</summary>
    private const long MainSchemaVersion = 1001;

    /// <summary>Main user version.</summary>
    private const long MainUserVersion = 101;

    /// <summary>Main application identifier.</summary>
    private const long MainApplicationId = 222;

    /// <summary>Attached schema version.</summary>
    private const long AttachedSchemaVersion = 2002;

    /// <summary>Attached user version.</summary>
    private const long AttachedUserVersion = 303;

    /// <summary>Attached application identifier.</summary>
    private const long AttachedApplicationId = 444;

    /// <summary>Reads distinct schema versions and application identifiers from the requested database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StorageReadsRequestedAttachedSchema()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = """
            CREATE TABLE main.items(id INTEGER);
            PRAGMA main.schema_version=1001;
            PRAGMA main.user_version=101;
            PRAGMA main.application_id=222;
            """);
        var connectionString = anchor.ConnectionString;
        var database = SqliteLive.Connect(() => AttachedConnection(connectionString));
        var main = await SqliteLive.StorageAsync(database, "main", CancellationToken.None).SingleAsync();
        var attached = await SqliteLive.StorageAsync(database, AttachedSchema, CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToInt64(main[SchemaVersion])).IsEqualTo(MainSchemaVersion);
        await Assert.That(Convert.ToInt64(main[UserVersion])).IsEqualTo(MainUserVersion);
        await Assert.That(Convert.ToInt64(main[ApplicationId])).IsEqualTo(MainApplicationId);
        await Assert.That(Convert.ToInt64(attached[SchemaVersion])).IsEqualTo(AttachedSchemaVersion);
        await Assert.That(Convert.ToInt64(attached[UserVersion])).IsEqualTo(AttachedUserVersion);
        await Assert.That(Convert.ToInt64(attached[ApplicationId])).IsEqualTo(AttachedApplicationId);
    }

    /// <summary>Creates a connection that initializes its own in-memory attached schema on open.</summary>
    /// <param name="connectionString">Settings for the shared main database.</param>
    /// <returns>A closed connection with attachment initialization.</returns>
    private static SqliteConnection AttachedConnection(string connectionString)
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

    /// <summary>Attaches and initializes the quoted schema without accessing disk.</summary>
    /// <param name="connection">Newly opened connection.</param>
    private static void Initialize(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            ATTACH DATABASE ':memory:' AS "aux.""quoted";
            CREATE TABLE "aux.""quoted".items(id INTEGER);
            PRAGMA "aux.""quoted".schema_version=2002;
            PRAGMA "aux.""quoted".user_version=303;
            PRAGMA "aux.""quoted".application_id=444;
            """;
        _ = command.ExecuteNonQuery();
    }
}
