// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SHOW DATABASES against connection-scoped attachments.</summary>
public sealed class SqlAttachmentDatabaseListingTests
{
    /// <summary>Shared SHOW DATABASES token.</summary>
    private const string ShowDatabases = "SHOW DATABASES";

    /// <summary>Shows the primary catalog first and aliases in ordinal order, preserving their spelling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsAndDetachesAliases()
    {
        await using var connection = new DatabaseConnection(new Database());
        await CheckAsync(connection, ShowDatabases, [SqlInformation.Catalog]);
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS Zulu", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS apple", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS Beta", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS alpha", CancellationToken.None);
        await CheckAsync(connection, ShowDatabases, [SqlInformation.Catalog, "Beta", "Zulu", "alpha", "apple"]);

        _ = await connection.ExecuteSqlAsync("DETACH zULu", CancellationToken.None);
        await CheckAsync(connection, ShowDatabases, [SqlInformation.Catalog, "Beta", "alpha", "apple"]);
        _ = await connection.ExecuteSqlAsync("DETACH BETA", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("DETACH ALPHA", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("DETACH APPLE", CancellationToken.None);
        await CheckAsync(connection, ShowDatabases, [SqlInformation.Catalog]);
    }

    /// <summary>Accepts case variations and comments in the listing statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommentsAndKeywordCase()
    {
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS MixedCase", CancellationToken.None);
        await CheckAsync(connection, "/* leading */ sHoW /* middle */ dAtAbAsEs; -- trailing\n", [SqlInformation.Catalog, "MixedCase"]);
    }

    /// <summary>Connections sharing a primary database see only their own attached aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListingsAreConnectionScoped()
    {
        var primary = new Database();
        await using var first = new DatabaseConnection(primary);
        await using var second = new DatabaseConnection(primary);
        _ = await first.ExecuteSqlAsync("ATTACH ':memory:' AS first", CancellationToken.None);
        _ = await second.ExecuteSqlAsync("ATTACH ':memory:' AS second", CancellationToken.None);
        await CheckAsync(first, ShowDatabases, [SqlInformation.Catalog, "first"]);
        await CheckAsync(second, ShowDatabases, [SqlInformation.Catalog, "second"]);
        _ = await first.ExecuteSqlAsync("DETACH FIRST", CancellationToken.None);
        await CheckAsync(first, ShowDatabases, [SqlInformation.Catalog]);
        await CheckAsync(second, ShowDatabases, [SqlInformation.Catalog, "second"]);
    }

    /// <summary>Checks the output column and ordered names of one listing.</summary>
    /// <param name="connection">Connection to query.</param>
    /// <param name="sql">Listing statement.</param>
    /// <param name="expected">Expected catalog names in order.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseConnection connection, string sql, string[] expected)
    {
        var rows = await connection.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index].Count).IsEqualTo(1);
            await Assert.That(rows[index]["database_name"]).IsEqualTo(expected[index]);
        }
    }
}
