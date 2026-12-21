// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks connection catalog and schema selection with USE.</summary>
public sealed class SqlCatalogUseTests
{
    /// <summary>Unqualified query against the selected catalog and schema.</summary>
    private const string SelectedQuery = "SELECT id FROM items";

    /// <summary>Explicit query against the primary catalog.</summary>
    private const string PrimaryQuery = "SELECT id FROM reactivedb.main.items";

    /// <summary>Value in the primary catalog.</summary>
    private const int PrimaryValue = 1;

    /// <summary>Value in the attached main schema.</summary>
    private const int AttachedValue = 2;

    /// <summary>Value in the attached reporting schema.</summary>
    private const int ReportingValue = 3;

    /// <summary>Switches the default catalog while fully qualified primary reads remain available.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SwitchesCatalogAndReturnsToPrimary()
    {
        await using var connection = await CreateConnectionAsync();
        await Assert.That(await ReadAsync(connection, SelectedQuery)).IsEqualTo(PrimaryValue);
        _ = await connection.ExecuteSqlAsync("USE aRcHiVe", CancellationToken.None);
        await Assert.That(await ReadAsync(connection, SelectedQuery)).IsEqualTo(AttachedValue);
        await Assert.That(await ReadAsync(connection, PrimaryQuery)).IsEqualTo(PrimaryValue);
        _ = await connection.ExecuteSqlAsync("USE reactivedb", CancellationToken.None);
        await Assert.That(await ReadAsync(connection, SelectedQuery)).IsEqualTo(PrimaryValue);
    }

    /// <summary>Quoted and mixed-case names select the requested attached schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedCatalogAndSchemaNames()
    {
        await using var connection = await CreateConnectionAsync();
        _ = await connection.ExecuteSqlAsync("USE \"aRcHiVe\".\"RePoRtInG\"", CancellationToken.None);
        await Assert.That(await ReadAsync(connection, SelectedQuery)).IsEqualTo(ReportingValue);
        await Assert.That(await ReadAsync(connection, PrimaryQuery)).IsEqualTo(PrimaryValue);
        _ = await connection.ExecuteSqlAsync("USE \"ArChIvE\"", CancellationToken.None);
        await Assert.That(await ReadAsync(connection, SelectedQuery)).IsEqualTo(AttachedValue);
        _ = await connection.ExecuteSqlAsync("USE \"ReAcTiVeDb\"", CancellationToken.None);
        await Assert.That(await ReadAsync(connection, SelectedQuery)).IsEqualTo(PrimaryValue);
    }

    /// <summary>Unknown catalogs and schemas fail without changing the selected namespace.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedSwitchPreservesSelection()
    {
        await using var connection = await CreateConnectionAsync();
        _ = await connection.ExecuteSqlAsync("USE archive.reporting", CancellationToken.None);
        await Assert.That(async () => await connection.ExecuteSqlAsync("USE missing_catalog", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(await ReadAsync(connection, SelectedQuery)).IsEqualTo(ReportingValue);
        await Assert.That(async () => await connection.ExecuteSqlAsync("USE archive.missing_schema", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(await ReadAsync(connection, SelectedQuery)).IsEqualTo(ReportingValue);
        await Assert.That(async () => await connection.ExecuteSqlAsync("USE missing_catalog.main", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(await ReadAsync(connection, SelectedQuery)).IsEqualTo(ReportingValue);
    }

    /// <summary>Filtered reductions bind to the catalog and schema selected at query creation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredAggregateCapturesSelectedSchema()
    {
        await using var connection = await CreateConnectionAsync();
        var token = CancellationToken.None;
        _ = await connection.ExecuteSqlAsync("USE Archive.Reporting", token);
        const string sql = "SELECT COUNT(*) FILTER (WHERE id IN (1, 3)) AS n, SUM(id) FILTER (WHERE id > 1) AS total FROM items";
        var captured = connection.QuerySql(sql, token);
        _ = await connection.ExecuteSqlAsync("USE Archive", token);
        var selected = await captured.SingleAsync(token);
        await Assert.That(selected["n"]).IsEqualTo(1L);
        await Assert.That(selected["total"]).IsEqualTo((decimal)ReportingValue);
        var active = await connection.QuerySql(sql, token).SingleAsync(token);
        await Assert.That(active["n"]).IsEqualTo(0L);
        await Assert.That(active["total"]).IsEqualTo((decimal)AttachedValue);
    }

    /// <summary>Builds catalogs with distinguishable values in each schema.</summary>
    /// <returns>A connection owning its attachment.</returns>
    private static async Task<DatabaseConnection> CreateConnectionAsync()
    {
        var connection = new DatabaseConnection(new Database());
        var token = CancellationToken.None;
        _ = await connection.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", token);
        _ = await connection.ExecuteSqlAsync("INSERT INTO items VALUES (1)", token);
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS Archive", token);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE archive.main.items (id INTEGER)", token);
        _ = await connection.ExecuteSqlAsync("INSERT INTO archive.main.items VALUES (2)", token);
        _ = await connection.ExecuteSqlAsync("CREATE SCHEMA archive.reporting", token);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE archive.reporting.items (id INTEGER)", token);
        _ = await connection.ExecuteSqlAsync("INSERT INTO archive.reporting.items VALUES (3)", token);
        return connection;
    }

    /// <summary>Reads the fixture's single integer value.</summary>
    /// <param name="connection">Connection being tested.</param>
    /// <param name="sql">Query selecting an identifier.</param>
    /// <returns>The selected value.</returns>
    private static async Task<object?> ReadAsync(DatabaseConnection connection, string sql) =>
        (await connection.QuerySql(sql, CancellationToken.None).SingleAsync())["id"];
}
