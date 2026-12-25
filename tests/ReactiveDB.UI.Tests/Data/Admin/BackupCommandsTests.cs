// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.SqlClient;
using Npgsql;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>Checks the command lines of backup tools and other text that no test server runs.</summary>
public sealed class BackupCommandsTests
{
    /// <summary>Location of the example server.</summary>
    private const string Location = "db.example.com:5433/shop";

    /// <summary>Account of the example.</summary>
    private const string User = "me";

    /// <summary>PostgreSQL commands name the server and quote only what needs it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PostgreSqlCommandIsComplete()
    {
        var settings = new NpgsqlConnectionStringBuilder { Host = "db.example.com" };
        await using var session = new ProviderSession(ProviderDialect.PostgreSql, settings.ConnectionString, "shop", Location);
        var request = new BackupRequest("shop", "shop copy.dump", false, false);
        var quote = OperatingSystem.IsWindows() ? '"' : '\'';
        await Assert.That(BackupCommands.Write(session, User, request))
            .IsEqualTo($"pg_dump --host=db.example.com --port=5433 --username=me --schema-only --format=custom {quote}--file=shop copy.dump{quote} shop");
        await Assert.That(BackupCommands.WriteRestore(session, User, request with { File = "a.sql", IsText = true })).StartsWith("psql --host=db.example.com");
        await Assert.That(BackupCommands.ExtensionOf(session, false)).IsEqualTo(".dump");
    }

    /// <summary>SQL Server backs up with a statement whose names and path are quoted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlServerWritesStatement()
    {
        var settings = new SqlConnectionStringBuilder { DataSource = "db.example.com" };
        await using var session = new ProviderSession(ProviderDialect.SqlServer, settings.ConnectionString, "shop", Location);
        var request = new BackupRequest("my]db", "it's.bak", true, false);
        await Assert.That(BackupCommands.Write(session, User, request)).IsEqualTo("BACKUP DATABASE [my]]db] TO DISK = N'it''s.bak' WITH COPY_ONLY, CHECKSUM, STATS = 10;");
        await Assert.That(BackupCommands.Write(session, User, request with { IsCompressed = true })).EndsWith("CHECKSUM, COMPRESSION, STATS = 10;");
        var tasks = MaintenanceTask.For(session);
        await Assert.That(tasks[1].Write(string.Empty, ["[a]", "[b]"])).IsEquivalentTo(["ALTER INDEX ALL ON [a] REORGANIZE", "ALTER INDEX ALL ON [b] REORGANIZE"]);
        const int check = 3;
        await Assert.That(tasks[check].Write("[dbo].[it's]", [])[0]).IsEqualTo("DBCC CHECKTABLE (N'[dbo].[it''s]') WITH NO_INFOMSGS");
        await Assert.That(tasks[^1].Write(string.Empty, [])[0]).IsEqualTo("DBCC SHRINKDATABASE (0) WITH NO_INFOMSGS");
        await Assert.That(AccessSql.Supports(session)).IsTrue();
        await Assert.That(ServerQueries.For(session)).IsSameReferenceAs(SqlServerQueries.All);
    }

    /// <summary>A server that is reached through a file and a database with a slash in its name are written correctly.</summary>
    /// <param name="location">Location of the server.</param>
    /// <param name="host">Expected host.</param>
    /// <param name="port">Expected port.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("/var/run/postgresql:5432/shop", "/var/run/postgresql", "5432")]
    [Arguments("::1:5433/a:1/b", "::1", "5433")]
    [Arguments("localhost:5432", "localhost", "5432")]
    public async Task AddressIsFound(string location, string host, string port)
    {
        var settings = new NpgsqlConnectionStringBuilder { Host = host };
        await using var session = new ProviderSession(ProviderDialect.PostgreSql, settings.ConnectionString, "shop", location);
        await Assert.That(BackupCommands.Write(session, User, new("shop", "a.dump", true, false))).StartsWith($"pg_dump --host={host} --port={port} --username=me ");
    }
}
