// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks connection catalog discovery after changing the active database.</summary>
public sealed class SqlCatalogUseDiscoveryTests
{
    /// <summary>Database listing command.</summary>
    private const string ShowDatabases = "SHOW DATABASES";

    /// <summary>Expanded table listing command.</summary>
    private const string ShowAll = "SHOW ALL TABLES";

    /// <summary>Expected expanded relations in catalog order.</summary>
    private const string AllRelations = "reactivedb.main.local_table,archive.main.remote_main,archive.reporting.remote_report,other.main.other_table";

    /// <summary>Switching to an attachment changes unqualified tables but preserves global discovery and explicit primary scopes.</summary>
    /// <param name="use">Catalog selection statement.</param>
    /// <param name="activeTable">Expected table in the active schema.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("USE archive", "remote_main")]
    [Arguments("USE archive.reporting", "remote_report")]
    public async Task DiscoveryAfterUse(string use, string activeTable)
    {
        var primary = new Database();
        var archive = new Database();
        var other = new Database();
        var token = CancellationToken.None;
        _ = await primary.ExecuteBatchAsync("CREATE TABLE local_table (i INTEGER); CREATE SCHEMA local_schema", token);
        _ = await archive.ExecuteBatchAsync("CREATE TABLE remote_main (i INTEGER); CREATE SCHEMA reporting; CREATE TABLE reporting.remote_report (i INTEGER)", token);
        _ = await other.ExecuteSqlAsync("CREATE TABLE other_table (i INTEGER)", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", archive, false, token);
        await connection.AttachAsync("other", other, false, token);

        await Assert.That(await NamesAsync(connection, ShowDatabases, "database_name")).IsEqualTo("reactivedb,archive,other");
        await Assert.That(await ExpandedAsync(connection)).IsEqualTo(AllRelations);
        _ = await connection.ExecuteSqlAsync(use, token);
        await Assert.That(await NamesAsync(connection, ShowDatabases, "database_name")).IsEqualTo("reactivedb,archive,other");
        await Assert.That(await ExpandedAsync(connection)).IsEqualTo(AllRelations);
        await Assert.That(await NamesAsync(connection, "SHOW TABLES", "name")).IsEqualTo(activeTable);
        await Assert.That(await NamesAsync(connection, "SHOW TABLES FROM reactivedb.main", "name")).IsEqualTo("local_table");
        await Assert.That(await NamesAsync(connection, "SHOW SCHEMAS FROM reactivedb", "schema_name"))
            .IsEqualTo("information_schema,local_schema,main");
        await Assert.That(await NamesAsync(connection, "SHOW SCHEMAS", "schema_name"))
            .IsEqualTo("information_schema,main,reporting");

        _ = await connection.ExecuteSqlAsync("USE reactivedb", token);
        await Assert.That(await NamesAsync(connection, "SHOW TABLES", "name")).IsEqualTo("local_table");
        await Assert.That(await ExpandedAsync(connection)).IsEqualTo(AllRelations);
    }

    /// <summary>Reads a single listing column in result order.</summary>
    /// <param name="connection">Connection whose scope is queried.</param>
    /// <param name="sql">Listing statement.</param>
    /// <param name="column">Column containing each name.</param>
    /// <returns>Comma-separated names.</returns>
    private static async Task<string> NamesAsync(DatabaseConnection connection, string sql, string column)
    {
        var names = new List<string>();
        await foreach (var row in connection.QuerySql(sql, CancellationToken.None))
        {
            names.Add((string)row[column]!);
        }

        return string.Join(',', names);
    }

    /// <summary>Reads database, schema and relation identity for each expanded listing row.</summary>
    /// <param name="connection">Connection whose catalogs are listed.</param>
    /// <returns>Comma-separated qualified names.</returns>
    private static async Task<string> ExpandedAsync(DatabaseConnection connection)
    {
        var names = new List<string>();
        await foreach (var row in connection.QuerySql(ShowAll, CancellationToken.None))
        {
            names.Add($"{row["database"]}.{row["schema"]}.{row["name"]}");
        }

        return string.Join(',', names);
    }
}
