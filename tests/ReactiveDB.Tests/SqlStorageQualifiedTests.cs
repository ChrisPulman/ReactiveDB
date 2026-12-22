// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks storage metadata resolution across attached catalogs and schemas.</summary>
public sealed class SqlStorageQualifiedTests
{
    /// <summary>Column Name.</summary>
    private const string ColumnName = "column_name";

    /// <summary>Qualified and unqualified storage requests resolve against the appropriate catalog and schema.</summary>
    /// <param name="sql">Storage metadata query.</param>
    /// <param name="column">Expected column name.</param>
    /// <param name="count">Expected logical row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("PRAGMA storage_info('shared')", "sales_value", 2L)]
    [Arguments("PRAGMA storage_info('archive.sales.shared')", "sales_value", 2L)]
    [Arguments("SELECT * FROM pragma_storage_info('archive.shared')", "archive_value", 3L)]
    [Arguments("PRAGMA storage_info('reactivedb.main.shared')", "primary_value", 1L)]
    [Arguments("SELECT * FROM pragma_storage_info('reactivedb.main.shared')", "primary_value", 1L)]
    [Arguments("PRAGMA storage_info('reactivedb.local.shared')", "local_value", 4L)]
    [Arguments("PRAGMA storage_info('sales.shared')", "sales_value", 2L)]
    public async Task ResolvesCatalogAndSchema(string sql, string column, long count)
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var archive = new Database();
        _ = await primary.ExecuteBatchAsync(
            "CREATE TABLE shared (primary_value INTEGER); INSERT INTO shared VALUES (1); "
            + "CREATE SCHEMA local; CREATE TABLE local.shared (local_value INTEGER); INSERT INTO local.shared VALUES (1), (2), (3), (4)", token);
        _ = await archive.ExecuteBatchAsync(
            "CREATE TABLE shared (archive_value INTEGER); INSERT INTO shared VALUES (1), (2), (3); "
            + "CREATE SCHEMA sales; CREATE TABLE sales.shared (sales_value INTEGER); INSERT INTO sales.shared VALUES (1), (2)", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", archive, false, token);
        _ = await connection.ExecuteSqlAsync("USE archive.sales", token);

        var rows = await connection.QuerySql(sql, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][ColumnName]).IsEqualTo(column);
        await Assert.That(rows[0]["count"] is long).IsTrue();
        await Assert.That((long)rows[0]["count"]!).IsEqualTo(count);
    }

    /// <summary>Resolves the default schema and explicit primary names before selecting an attachment.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultCatalog()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE readings (value INTEGER)", token);
        await using var connection = new DatabaseConnection(database);
        var info = await connection.QuerySql("PRAGMA storage_info('readings')", token).SingleAsync(token);
        var primary = await database.Current.QuerySql("PRAGMA storage_info('reactivedb.main.readings')", token).SingleAsync(token);
        await Assert.That(info[ColumnName]).IsEqualTo(primary[ColumnName]);
    }

    /// <summary>Unqualified inspection uses temporary shadowing and the current search path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SearchPath()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string query = "PRAGMA storage_info('events')";
        await Assert.That(async () => await db.Current.QuerySql(query, token).ToArrayAsync(token)).Throws<KeyNotFoundException>();
        _ = await db.ExecuteBatchAsync("CREATE SCHEMA audit; CREATE TABLE audit.events (recorded INTEGER)", token);
        _ = await db.ExecuteSqlAsync("SET search_path = 'audit,main'", token);
        var before = await db.Current.QuerySql(query, token).SingleAsync(token);
        await Assert.That(before[ColumnName]).IsEqualTo("recorded");
        _ = await db.ExecuteSqlAsync("CREATE TEMP TABLE events (staged INTEGER)", token);
        var temporary = await db.Current.QuerySql(query, token).SingleAsync(token);
        await Assert.That(temporary[ColumnName]).IsEqualTo("staged");
    }

    /// <summary>An unknown explicitly qualified catalog is rejected.</summary>
    /// <param name="sql">Storage metadata query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("PRAGMA storage_info('missing.main.shared')")]
    [Arguments("SELECT * FROM pragma_storage_info('missing.main.shared')")]
    public async Task UnknownCatalogThrows(string sql)
    {
        await using var connection = new DatabaseConnection(new Database());
        await Assert.That(async () => await connection.QuerySql(sql, CancellationToken.None).ToArrayAsync())
            .Throws<KeyNotFoundException>();
    }
}
