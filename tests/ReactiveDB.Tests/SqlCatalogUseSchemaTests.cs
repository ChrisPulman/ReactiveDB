// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks connection-local USE selection across catalogs and schemas.</summary>
public sealed class SqlCatalogUseSchemaTests
{
    /// <summary>Shared archive test text.</summary>
    private const string ArchiveText = "archive";

    /// <summary>Qualified and unqualified schema selections resolve within the selected catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectsSchemasWithinCurrentCatalog()
    {
        var primary = await CreatePrimaryAsync();
        var borrowed = await CreateBorrowedAsync();
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync(ArchiveText, borrowed, false, CancellationToken.None);

        _ = await connection.ExecuteSqlAsync("USE archive.reporting", CancellationToken.None);
        await Assert.That(await ReadValueAsync(connection)).IsEqualTo("attached-reporting");
        _ = await connection.ExecuteSqlAsync("USE secondary", CancellationToken.None);
        await Assert.That(await ReadValueAsync(connection)).IsEqualTo("attached-secondary");
        _ = await connection.ExecuteSqlAsync("USE reactivedb.home", CancellationToken.None);
        await Assert.That(await ReadValueAsync(connection)).IsEqualTo("primary-home");

        await Assert.That(await SharedSchemaAsync(primary)).IsEqualTo("base");
        await Assert.That(await SharedSchemaAsync(borrowed)).IsEqualTo("base");
    }

    /// <summary>An alias wins a single-part collision; qualification selects the primary schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CatalogAliasWinsSchemaCollision()
    {
        var primary = await CreatePrimaryAsync();
        var borrowed = await CreateBorrowedAsync();
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync(ArchiveText, borrowed, false, CancellationToken.None);

        _ = await connection.ExecuteSqlAsync("USE archive", CancellationToken.None);
        await Assert.That(await ReadValueAsync(connection)).IsEqualTo("attached-main");
        _ = await connection.ExecuteSqlAsync("USE reactivedb.archive", CancellationToken.None);
        await Assert.That(await ReadValueAsync(connection)).IsEqualTo("primary-archive");
        await Assert.That(await SharedSchemaAsync(primary)).IsEqualTo("base");
        await Assert.That(await SharedSchemaAsync(borrowed)).IsEqualTo("base");
    }

    /// <summary>Independent connections selecting a borrowed catalog do not modify either shared search path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BorrowedHandleSelectionsRemainIndependent()
    {
        var primary = await CreatePrimaryAsync();
        var borrowed = await CreateBorrowedAsync();
        await using var first = new DatabaseConnection(primary);
        await using var second = new DatabaseConnection(primary);
        await first.AttachAsync(ArchiveText, borrowed, false, CancellationToken.None);
        await second.AttachAsync(ArchiveText, borrowed, false, CancellationToken.None);

        _ = await first.ExecuteSqlAsync("USE archive.reporting", CancellationToken.None);
        await Assert.That(await ReadValueAsync(second)).IsEqualTo("primary-base");
        _ = await second.ExecuteSqlAsync("USE archive.secondary", CancellationToken.None);
        await Assert.That(await ReadValueAsync(first)).IsEqualTo("attached-reporting");
        await Assert.That(await ReadValueAsync(second)).IsEqualTo("attached-secondary");
        await Assert.That(await SharedSchemaAsync(primary)).IsEqualTo("base");
        await Assert.That(await SharedSchemaAsync(borrowed)).IsEqualTo("base");
    }

    /// <summary>Builds the primary catalog with a colliding schema and a nondefault shared path.</summary>
    /// <returns>Prepared primary database.</returns>
    private static async Task<Database> CreatePrimaryAsync()
    {
        var db = new Database();
        _ = await db.ExecuteBatchAsync(
            "CREATE SCHEMA base; CREATE SCHEMA archive; CREATE SCHEMA home; "
            + "CREATE TABLE base.marker (value VARCHAR); INSERT INTO base.marker VALUES ('primary-base'); "
            + "CREATE TABLE archive.marker (value VARCHAR); INSERT INTO archive.marker VALUES ('primary-archive'); "
            + "CREATE TABLE home.marker (value VARCHAR); INSERT INTO home.marker VALUES ('primary-home'); "
            + "SET search_path = 'base,main'", CancellationToken.None);
        return db;
    }

    /// <summary>Builds the borrowed catalog with distinct values and a nondefault shared path.</summary>
    /// <returns>Prepared borrowed database.</returns>
    private static async Task<Database> CreateBorrowedAsync()
    {
        var db = new Database();
        _ = await db.ExecuteBatchAsync(
            "CREATE SCHEMA base; CREATE SCHEMA reporting; CREATE SCHEMA secondary; "
            + "CREATE TABLE main.marker (value VARCHAR); INSERT INTO main.marker VALUES ('attached-main'); "
            + "CREATE TABLE base.marker (value VARCHAR); INSERT INTO base.marker VALUES ('attached-base'); "
            + "CREATE TABLE reporting.marker (value VARCHAR); INSERT INTO reporting.marker VALUES ('attached-reporting'); "
            + "CREATE TABLE secondary.marker (value VARCHAR); INSERT INTO secondary.marker VALUES ('attached-secondary'); "
            + "SET search_path = 'base,main'", CancellationToken.None);
        return db;
    }

    /// <summary>Reads the marker resolved by a connection's active selection.</summary>
    /// <param name="connection">Connection to query.</param>
    /// <returns>Resolved marker.</returns>
    private static async Task<object?> ReadValueAsync(DatabaseConnection connection) =>
        (await connection.QuerySql("SELECT value FROM marker", CancellationToken.None).SingleAsync())["value"];

    /// <summary>Reads a borrowed database's own shared search-path head.</summary>
    /// <param name="database">Underlying database.</param>
    /// <returns>Current shared schema.</returns>
    private static async Task<object?> SharedSchemaAsync(Database database) =>
        (await database.Current.QuerySql("SELECT current_schema() AS name", CancellationToken.None).SingleAsync())["name"];
}
