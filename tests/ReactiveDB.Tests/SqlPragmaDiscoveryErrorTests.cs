// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed no-argument discovery pragmas are rejected as complete statements.</summary>
public sealed class SqlPragmaDiscoveryErrorTests
{
    /// <summary>Catalog count.</summary>
    private const int CatalogCount = 2;

    /// <summary>Rejects arguments, assignments and trailing SQL without changing connection or database state.</summary>
    /// <param name="sql">Malformed discovery command.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("PRAGMA database_list(1)")]
    [Arguments("PRAGMA database_list = 1")]
    [Arguments("PRAGMA database_list; DETACH extra")]
    [Arguments("PRAGMA database_list; UPDATE marker SET value = 'changed'")]
    [Arguments("PRAGMA version(1)")]
    [Arguments("PRAGMA version = 1")]
    [Arguments("PRAGMA version; DETACH extra")]
    [Arguments("PRAGMA version; UPDATE marker SET value = 'changed'")]
    [Arguments("PRAGMA platform(1)")]
    [Arguments("PRAGMA platform = 1")]
    [Arguments("PRAGMA platform; DETACH extra")]
    [Arguments("PRAGMA platform; UPDATE marker SET value = 'changed'")]
    public async Task RejectsMalformedCommandsBeforeMutation(string sql)
    {
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE marker (value TEXT)", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("INSERT INTO marker VALUES ('original')", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS extra", CancellationToken.None);

        await Assert.That(async () => await connection.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

        var databases = await connection.QuerySql("SHOW DATABASES", CancellationToken.None).ToArrayAsync();
        await Assert.That(databases.Length).IsEqualTo(CatalogCount);
        await Assert.That(databases[1]["database_name"]).IsEqualTo("extra");
        var rows = await connection.QuerySql("SELECT value FROM marker", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["value"]).IsEqualTo("original");
    }
}
